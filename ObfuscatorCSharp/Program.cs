using System;
using Microsoft.Build.Locator;
using System.IO;
using System.Security.Cryptography;

namespace ObfuscatorCSharp
{
    public class Program
    {
        public static void Main(string[] args)
        {
            //MSBuildLocator.RegisterDefaults();

            Console.WriteLine("Do you want to obfuscate one file or a project? \nY/N");
            
            bool mode = Console.ReadLine().Equals("Y") ? false : true;

            Console.WriteLine("Enter the input file path");

            string filePath = Console.ReadLine();

            Console.WriteLine("Enter the output file path");

            string outputFilePath = Console.ReadLine();

            Obfuscator obfuscator = Obfuscator.GetInstance();

            obfuscator.Obfuscate(mode, filePath, outputFilePath);
        }
    }
}

