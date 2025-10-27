using System.Security.Cryptography;
using Microsoft.CodeAnalysis;
using Microsoft.CodeAnalysis.CSharp;
using Microsoft.CodeAnalysis.CSharp.Syntax;

namespace ObfuscatorCSharp
{
    internal class ObfuscatingRewriter : CSharpSyntaxRewriter
    {
        private readonly SemanticModel _model;
        private readonly Dictionary<string, string> _renamedSymbols;
        private readonly byte[] _aesKey;
        private readonly Random _random;

        public ObfuscatingRewriter(SemanticModel model, Dictionary<string, string> renamedSymbols, byte[] aesKey, Random random)
        {
            _model = model;
            _renamedSymbols = renamedSymbols;
            _aesKey = aesKey;
            _random = random;
        }

        public override SyntaxNode VisitLiteralExpression(LiteralExpressionSyntax node)
        {
            if (node.Ancestors().Any(a => a.IsKind(SyntaxKind.AttributeArgument)))
            {
                return base.VisitLiteralExpression(node);
            }

            if (node.Token.Value is string stringValue)
            {
                string encrypted = EncryptString(stringValue, _aesKey);
                return SyntaxFactory.InvocationExpression(
                    SyntaxFactory.ParseExpression("__ObfHelpers.__StringDecryptor.__Decrypt"),
                    SyntaxFactory.ArgumentList(
                        SyntaxFactory.SingletonSeparatedList(
                            SyntaxFactory.Argument(
                                SyntaxFactory.LiteralExpression(
                                    SyntaxKind.StringLiteralExpression,
                                    SyntaxFactory.Literal(encrypted)
                                )
                            )
                        )
                    )
                );
            }
            return base.VisitLiteralExpression(node);
        }

        public override SyntaxNode VisitIdentifierName(IdentifierNameSyntax node)
        {
            var symbol = _model.GetSymbolInfo(node).Symbol;
            if (symbol == null || IsSystemOrReserved(symbol))
                return node;

            string originalName = symbol.Name;
            if (string.IsNullOrEmpty(originalName) || originalName.StartsWith("__"))
                return node;

            if (!_renamedSymbols.TryGetValue(originalName, out string newName))
            {
                char prefix = symbol.Kind switch
                {
                    SymbolKind.Method => 'M',
                    SymbolKind.Field => 'F',
                    SymbolKind.Property => 'P',
                    SymbolKind.Local => 'L',
                    SymbolKind.Parameter => 'A',
                    _ => 'X'
                };
                string randomPart = Guid.NewGuid().ToString("N").Substring(0, 10);
                newName = $"__{prefix}{randomPart}";
                _renamedSymbols[originalName] = newName;
            }

            return SyntaxFactory.IdentifierName(newName);
        }

        private bool IsSystemOrReserved(ISymbol symbol)
        {
            if (symbol.ContainingNamespace?.ToString().StartsWith("System") == true)
                return true;
            if (symbol.Kind == SymbolKind.Namespace)
                return true;
            var reserved = new[] { "Main", "ToString", "Equals", "GetHashCode", "GetType", "Finalize" };
            return reserved.Contains(symbol.Name);
        }

        private string EncryptString(string plainText, byte[] key)
        {
            using (var aes = Aes.Create())
            {
                aes.Key = key;
                aes.GenerateIV();
                aes.Mode = CipherMode.CBC;
                aes.Padding = PaddingMode.PKCS7;

                byte[] plainBytes = System.Text.Encoding.UTF8.GetBytes(plainText);
                byte[] cipherBytes = aes.CreateEncryptor().TransformFinalBlock(plainBytes, 0, plainBytes.Length);

                byte[] result = new byte[16 + cipherBytes.Length];
                Array.Copy(aes.IV, result, 16);
                Array.Copy(cipherBytes, 0, result, 16, cipherBytes.Length);
                return Convert.ToBase64String(result);
            }
        }

        public override SyntaxNode VisitMethodDeclaration(MethodDeclarationSyntax node)
        {
            var body = node.Body;
            if (body != null && _random.NextDouble() < 0.35)
            {
                var junk = GenerateJunkCode();
                body = body.WithStatements(body.Statements.Insert(0, junk));
                return node.WithBody(body);
            }
            return base.VisitMethodDeclaration(node);
        }

        private StatementSyntax GenerateJunkCode()
        {
            // Создаём: if (DateTime.Now % 2 == 3) { int __junk123 = 456; }
            var dateTimeNow = SyntaxFactory.MemberAccessExpression(
                SyntaxKind.SimpleMemberAccessExpression,
                SyntaxFactory.IdentifierName("global::System.DateTime"),
                SyntaxFactory.IdentifierName("Now")
            );

            var moduloExpr = SyntaxFactory.BinaryExpression(
                SyntaxKind.ModuloExpression,
                dateTimeNow,
                SyntaxFactory.LiteralExpression(SyntaxKind.NumericLiteralExpression, SyntaxFactory.Literal(2))
            );

            var condition = SyntaxFactory.BinaryExpression(
                SyntaxKind.EqualsExpression,
                moduloExpr,
                SyntaxFactory.LiteralExpression(SyntaxKind.NumericLiteralExpression, SyntaxFactory.Literal(3))
            );

            var variableDecl = SyntaxFactory.LocalDeclarationStatement(
                SyntaxFactory.VariableDeclaration(
                    SyntaxFactory.PredefinedType(SyntaxFactory.Token(SyntaxKind.IntKeyword)),
                    SyntaxFactory.SingletonSeparatedList(
                        SyntaxFactory.VariableDeclarator(
                            SyntaxFactory.Identifier($"__junk{_random.Next(1000)}"),
                            null,
                            SyntaxFactory.EqualsValueClause(
                                SyntaxFactory.LiteralExpression(
                                    SyntaxKind.NumericLiteralExpression,
                                    SyntaxFactory.Literal(_random.Next())
                                )
                            )
                        )
                    )
                )
            );

            return SyntaxFactory.IfStatement(
                condition,
                SyntaxFactory.Block(variableDecl)
            );
        }
    }
}
