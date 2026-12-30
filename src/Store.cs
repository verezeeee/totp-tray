using System;
using System.Collections.Generic;
using System.IO;
using System.Security.Cryptography;
using System.Text;
using System.Web.Script.Serialization;

namespace TotpTray
{
    /// <summary>Contas em arquivo criptografado com DPAPI, no escopo do usuário do Windows.</summary>
    public class Store
    {
        private static readonly byte[] Entropy = Encoding.UTF8.GetBytes("TotpTray.v1");
        private readonly string path; // null = só em memória (modo demo)

        public List<Account> Accounts { get; private set; }

        private Store(string path, List<Account> accounts)
        {
            this.path = path;
            Accounts = accounts;
        }

        public static string DefaultPath
        {
            get
            {
                return Path.Combine(
                    Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData),
                    "TotpTray", "accounts.dat");
            }
        }

        public static Store Open(string path)
        {
            if (!File.Exists(path)) return new Store(path, new List<Account>());
            byte[] plain = ProtectedData.Unprotect(File.ReadAllBytes(path), Entropy, DataProtectionScope.CurrentUser);
            try
            {
                List<Account> accounts =
                    new JavaScriptSerializer().Deserialize<List<Account>>(Encoding.UTF8.GetString(plain));
                return new Store(path, accounts ?? new List<Account>());
            }
            finally { Array.Clear(plain, 0, plain.Length); }
        }

        public static Store Demo()
        {
            // Chaves públicas de exemplo. Não protegem conta nenhuma.
            return new Store(null, new List<Account>
            {
                new Account { Name = "Teste GitHub", Secret = "JBSWY3DPEHPK3PXP", Favorite = true },
                new Account { Name = "Teste AWS", Secret = "GEZDGNBVGY3TQOJQGEZDGNBVGY3TQOJQ", Favorite = true },
                new Account { Name = "Teste com nome bem comprido para cortar", Secret = "KRSXG5CTMVRXEZLU" },
                new Account { Name = "Teste 8 dígitos", Secret = "GEZDGNBVGY3TQOJQGEZDGNBVGY3TQOJQ", Digits = 8 }
            });
        }

        public void Save()
        {
            if (path == null) return;
            Directory.CreateDirectory(Path.GetDirectoryName(path));
            byte[] plain = Encoding.UTF8.GetBytes(new JavaScriptSerializer().Serialize(Accounts));
            try
            {
                byte[] encrypted = ProtectedData.Protect(plain, Entropy, DataProtectionScope.CurrentUser);
                // Grava ao lado e troca: queda no meio não corrompe o arquivo atual.
                string temp = path + ".tmp";
                File.WriteAllBytes(temp, encrypted);
                if (File.Exists(path)) File.Replace(temp, path, null);
                else File.Move(temp, path);
            }
            finally { Array.Clear(plain, 0, plain.Length); }
        }
    }
}
