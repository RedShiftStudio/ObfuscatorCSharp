using System;
using System.Collections.Generic;
using System.Linq;
using System.Text;
using System.Threading.Tasks;
using System.Xml.Linq;
using Microsoft.CodeAnalysis.CSharp;
using Microsoft.CodeAnalysis;

namespace ObfuscatorCSharp
{/// <summary>
 /// Этот основной класс для использования обфускации
 ///</summary>
    internal class Obfuscator
    {
        byte[] _aesKey;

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
            MainObfuscate(new List<string>() {filePath}, outputPath);
        }

        private void ObfuscateProject(string filePath, string outputPath)
        {
            var sourceFiles = GetFilesFromProject(filePath);

            MainObfuscate(sourceFiles, outputPath);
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

        private void MainObfuscate(List<string> sourceFiles, string outputPath)
        {
            var trees = sourceFiles.Select(f => CSharpSyntaxTree.ParseText(File.ReadAllText(f), path: f)).ToList();
            var compilation = CSharpCompilation.Create("Temp")
                .WithOptions(new CSharpCompilationOptions(OutputKind.DynamicallyLinkedLibrary))
                .AddSyntaxTrees(trees)
                .AddReferences(GetSystemReferences());
            sourceFiles.ForEach(x =>
            {

            });
        }

        private IEnumerable<MetadataReference> GetSystemReferences()
        {
            yield return MetadataReference.CreateFromFile(typeof(object).Assembly.Location);

            yield return MetadataReference.CreateFromFile(typeof(Console).Assembly.Location);

            yield return MetadataReference.CreateFromFile(typeof(System.Runtime.AssemblyTargetedPatchBandAttribute).Assembly.Location);

            yield return MetadataReference.CreateFromFile(typeof(System.Collections.Generic.List<>).Assembly.Location);

            yield return MetadataReference.CreateFromFile(typeof(System.Linq.Enumerable).Assembly.Location);
        }

        //публичный метод для получения нашего класса
        public static Obfuscator GetInstance() => _instance.Value;
    }
}
