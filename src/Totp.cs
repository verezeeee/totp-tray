using System;
using System.Collections.Generic;
using System.Security.Cryptography;
using System.Text;

namespace TotpTray
{
    public class Account
    {
        public string Name { get; set; }
        public string Secret { get; set; }
        public string Algorithm { get; set; }
        public int Digits { get; set; }
        public int Period { get; set; }
        public bool Favorite { get; set; }

        public Account()
        {
            Algorithm = "SHA1";
            Digits = 6;
            Period = 30;
        }
    }

    /// <summary>TOTP (RFC 6238) sobre HOTP (RFC 4226).</summary>
    public static class Totp
    {
        private static readonly DateTime Epoch = new DateTime(1970, 1, 1, 0, 0, 0, DateTimeKind.Utc);

        public static long UnixNow()
        {
            return (long)(DateTime.UtcNow - Epoch).TotalSeconds;
        }

        public static string Code(Account a, long unixSeconds)
        {
            return Code(Base32Decode(a.Secret), a.Algorithm, a.Digits, a.Period, unixSeconds);
        }

        public static string Code(byte[] key, string algorithm, int digits, int period, long unixSeconds)
        {
            byte[] counter = BitConverter.GetBytes(unixSeconds / period);
            if (BitConverter.IsLittleEndian) Array.Reverse(counter);

            byte[] hash;
            using (HMAC hmac = CreateHmac(algorithm, key)) hash = hmac.ComputeHash(counter);

            int offset = hash[hash.Length - 1] & 0x0F;
            int binary = ((hash[offset] & 0x7F) << 24) | (hash[offset + 1] << 16)
                       | (hash[offset + 2] << 8) | hash[offset + 3];
            int modulo = 1;
            for (int i = 0; i < digits; i++) modulo *= 10;
            return (binary % modulo).ToString().PadLeft(digits, '0');
        }

        public static int SecondsLeft(int period, long unixSeconds)
        {
            return period - (int)(unixSeconds % period);
        }

        private static HMAC CreateHmac(string algorithm, byte[] key)
        {
            switch (algorithm)
            {
                case "SHA1": return new HMACSHA1(key);
                case "SHA256": return new HMACSHA256(key);
                case "SHA512": return new HMACSHA512(key);
                default: throw new FormatException("Algoritmo não suportado.");
            }
        }

        public static byte[] Base32Decode(string text)
        {
            const string alphabet = "ABCDEFGHIJKLMNOPQRSTUVWXYZ234567";
            List<byte> output = new List<byte>();
            int buffer = 0, bits = 0;
            foreach (char raw in text.ToUpperInvariant())
            {
                if (raw == ' ' || raw == '-' || raw == '=') continue;
                int value = alphabet.IndexOf(raw);
                if (value < 0) throw new FormatException("Chave inválida: use só letras A-Z e números 2-7.");
                buffer = ((buffer << 5) | value) & 0xFFF;
                bits += 5;
                if (bits >= 8)
                {
                    bits -= 8;
                    output.Add((byte)((buffer >> bits) & 0xFF));
                }
            }
            if (output.Count == 0) throw new FormatException("Chave vazia.");
            return output.ToArray();
        }

        /// <summary>Aceita a chave em texto (base32) ou um endereço otpauth://totp/...</summary>
        public static Account Parse(string name, string input)
        {
            input = (input ?? "").Trim();
            Account account = new Account();
            string label = "";

            if (input.StartsWith("otpauth:", StringComparison.OrdinalIgnoreCase))
            {
                Uri uri;
                if (!Uri.TryCreate(input, UriKind.Absolute, out uri)
                    || !uri.Host.Equals("totp", StringComparison.OrdinalIgnoreCase))
                    throw new FormatException("Só otpauth://totp é suportado.");

                label = Uri.UnescapeDataString(uri.AbsolutePath.TrimStart('/'));
                foreach (string pair in uri.Query.TrimStart('?').Split('&'))
                {
                    int eq = pair.IndexOf('=');
                    if (eq < 0) continue;
                    string value = Uri.UnescapeDataString(pair.Substring(eq + 1));
                    switch (pair.Substring(0, eq).ToLowerInvariant())
                    {
                        case "secret": account.Secret = value; break;
                        case "algorithm": account.Algorithm = value.ToUpperInvariant(); break;
                        case "digits": account.Digits = ParseInt(value); break;
                        case "period": account.Period = ParseInt(value); break;
                    }
                }
            }
            else
            {
                account.Secret = input;
            }

            account.Name = string.IsNullOrWhiteSpace(name) ? label : name.Trim();
            if (string.IsNullOrWhiteSpace(account.Name)) throw new FormatException("Informe um nome para a conta.");
            if (account.Digits < 6 || account.Digits > 8) throw new FormatException("Quantidade de dígitos inválida.");
            if (account.Period < 1 || account.Period > 300) throw new FormatException("Período inválido.");
            account.Secret = (account.Secret ?? "").Replace(" ", "").Replace("-", "").ToUpperInvariant();
            Code(account, 0); // valida chave e algoritmo
            return account;
        }

        private static int ParseInt(string value)
        {
            int result;
            if (!int.TryParse(value, out result)) throw new FormatException("Número inválido no endereço otpauth.");
            return result;
        }

        public static string Pretty(string code)
        {
            int half = code.Length / 2;
            return code.Substring(0, half) + " " + code.Substring(half);
        }
    }
}
