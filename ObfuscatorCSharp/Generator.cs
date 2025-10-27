using System;
using System.Collections.Generic;
using System.Linq;
using System.Security.Cryptography;
using System.Text;
using System.Threading.Tasks;

namespace ObfuscatorCSharp
{
    internal class Generator
    {
        /// <summary>
        /// метод для генерации безопасного ключа
        /// </summary>
        public byte[] Generate()
        {
            byte[] aesKey = new byte[32];

            using (var rnd = RandomNumberGenerator.Create())
            {
                rnd.GetBytes(aesKey);
            }

            return aesKey;
        }
    }
}
