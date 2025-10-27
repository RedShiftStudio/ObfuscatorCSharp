using System.Xml.Linq;
using Microsoft.CodeAnalysis;
using Microsoft.CodeAnalysis.CSharp;
using Microsoft.CodeAnalysis.CSharp.Syntax;

namespace ObfuscatorCSharp
{/// <summary>
 /// Этот основной класс для использования обфускации
 ///</summary>
    internal class Obfuscator
    {
        private byte[] _aesKey;

        private readonly Random _random = new Random();

        private readonly Dictionary<string, string> _renamedSymbols = new Dictionary<string, string>();

        //создаем отложенную инициализацию для паттерна Singletone(потокобезопасен)
        private static readonly Lazy<Obfuscator> _instance = new Lazy<Obfuscator>(()
            => new Obfuscator());

        //защищаем конструктор, чтобы его нельзя было вызвать
        private Obfuscator() { }

        private void GenerateKey()
        {
            _aesKey = new Generator().Generate();
        }

        public void Obfuscate(bool obfuscateProject, string filePath, string outputPath)
        {
            Console.WriteLine("Generating key...");

            GenerateKey();

            Console.WriteLine("Obfuscating source code...");

            if (obfuscateProject)
            {
                ObfuscateProject(filePath, outputPath);
            }
            else
            {
                ObfuscateFile(filePath, outputPath);
            }
        }

        private void ObfuscateFile(string filePath, string outputPath)
        {
            MainObfuscate(new List<string>() { filePath }, outputPath, filePath);
        }

        private void ObfuscateProject(string filePath, string outputPath)
        {
            var sourceFiles = GetFilesFromProject(filePath);

            MainObfuscate(sourceFiles, outputPath, filePath);
        }

        private List<string> GetFilesFromProject(string filePath)
        {
            var doc = XDocument.Load(filePath);

            var ns = doc.Root?.Name.Namespace;

            var items = doc.Descendants(ns + "Compile")
                .Where(e => e.Attribute("Include")?.Value.EndsWith(".cs") == true)
                .Select(e => e.Attribute("Include")!.Value)
                .ToList();

            if (!items.Any()) return Directory.GetFiles
                    (Path.GetDirectoryName(filePath)!, "*.cs", SearchOption.AllDirectories).ToList();

            return items.Select(i
                => Path.GetFullPath(Path.Combine(Path.GetDirectoryName(filePath)!, i))).ToList();
        }

        private void MainObfuscate(List<string> sourceFiles, string outputPath, string projectPath)
        {
            var fileToTree = new Dictionary<string, SyntaxTree>();
            var trees = new List<SyntaxTree>();

            foreach (var filePath in sourceFiles)
            {
                string sourceText = File.ReadAllText(filePath);
                var tree = CSharpSyntaxTree.ParseText(sourceText, path: filePath); // ← один экземпляр
                fileToTree[filePath] = tree;
                trees.Add(tree);
            }

            // 3. Создаём компиляцию с теми же деревьями
            var compilation = CSharpCompilation.Create("ObfuscatedAssembly")
                .WithOptions(new CSharpCompilationOptions(OutputKind.DynamicallyLinkedLibrary))
                .AddSyntaxTrees(trees)
                .AddReferences(GetSystemReferences());

            // 4. Обфускация: используем ТЕ ЖЕ деревья из fileToTree
            bool firstFile = true;

            foreach (var filePath in sourceFiles)
            {
                var tree = fileToTree[filePath]; // ← тот же объект, что в компиляции!
                var root = tree.GetRoot();
                var model = compilation.GetSemanticModel(tree); // ✅ Теперь работает!

                var rewriter = new ObfuscatingRewriter(model, _renamedSymbols, _aesKey, _random);
                var newRoot = rewriter.Visit(root);

                if (firstFile)
                {
                    newRoot = AddHelperClass(newRoot);
                    firstFile = false;
                }

                string relPath = Path.GetRelativePath(Path.GetDirectoryName(projectPath)!, filePath);
                string outPath = Path.Combine(outputPath, relPath);
                Directory.CreateDirectory(Path.GetDirectoryName(outPath)!);
                File.WriteAllText(outPath, newRoot.NormalizeWhitespace().ToFullString());
            }

            // Копируем .csproj
            File.Copy(projectPath, Path.Combine(outputPath, Path.GetFileName(projectPath)), true);
        }

        private IEnumerable<MetadataReference> GetSystemReferences()
        {
            yield return MetadataReference.
                CreateFromFile(typeof(object).Assembly.Location);

            yield return MetadataReference.
                CreateFromFile(typeof(Console).Assembly.Location);

            yield return MetadataReference.
                CreateFromFile(typeof(System.Runtime.AssemblyTargetedPatchBandAttribute).Assembly.Location);

            yield return MetadataReference.
                CreateFromFile(typeof(System.Collections.Generic.List<>).Assembly.Location);

            yield return MetadataReference.
                CreateFromFile(typeof(System.Linq.Enumerable).Assembly.Location);
        }

        private SyntaxNode AddHelperClass(SyntaxNode root)
        {
            string keyB64 = Convert.ToBase64String(_aesKey);
            string helperCode = $@"
namespace __ObfHelpers
{{
    static class __StringDecryptor
    {{
        private static readonly byte[] __key = global::System.Convert.FromBase64String(""{keyB64}"");
        public static string __Decrypt(string __enc)
        {{
            byte[] __data = global::System.Convert.FromBase64String(__enc);
            if (__data.Length < 16) throw new global::System.Exception(""Invalid"");
            byte[] __iv = new byte[16];
            global::System.Array.Copy(__data, 0, __iv, 0, 16);
            byte[] __cipher = new byte[__data.Length - 16];
            global::System.Array.Copy(__data, 16, __cipher, 0, __cipher.Length);

            using (var __aes = global::System.Security.Cryptography.Aes.Create())
            {{
                __aes.Key = __key;
                __aes.IV = __iv;
                __aes.Mode = global::System.Security.Cryptography.CipherMode.CBC;
                __aes.Padding = global::System.Security.Cryptography.PaddingMode.PKCS7;
                return global::System.Text.Encoding.UTF8.GetString(
                    __aes.CreateDecryptor().TransformFinalBlock(__cipher, 0, __cipher.Length)
                );
            }}
        }}
    }}
}}";
            var helperTree = CSharpSyntaxTree.ParseText(helperCode);
            var helperClass = helperTree.GetRoot().DescendantNodes().OfType<ClassDeclarationSyntax>().First();

            var namespaceDecl = root.DescendantNodes().OfType<NamespaceDeclarationSyntax>().FirstOrDefault();
            if (namespaceDecl != null)
            {
                var newNamespace = namespaceDecl.AddMembers(helperClass);
                return root.ReplaceNode(namespaceDecl, newNamespace);
            }
            else
            {
                return root is CompilationUnitSyntax cu
                    ? cu.AddMembers(helperClass)
                    : root;
            }
        }

        //публичный метод для получения нашего класса
        public static Obfuscator GetInstance() => _instance.Value;
    }
}
