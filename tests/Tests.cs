using System;
using System.Drawing;
using System.IO;
using System.Text;
using System.Windows.Forms;

namespace TotpTray
{
    internal static class Tests
    {
        private static int failures;

        private static void Equal(string name, object expected, object actual)
        {
            bool ok = Equals(expected, actual);
            if (!ok) failures++;
            Console.WriteLine((ok ? "ok    " : "FALHA ") + name + (ok ? "" : ": esperado " + expected + ", veio " + actual));
        }

        private static void Rejects(string name, string label, string input)
        {
            try { Totp.Parse(label, input); Equal(name, "FormatException", "aceitou"); }
            catch (FormatException) { Equal(name, true, true); }
        }

        [STAThread]
        private static int Main(string[] args)
        {
            // Vetores do apêndice B da RFC 6238.
            const string d = "1234567890";
            byte[] k1 = Encoding.ASCII.GetBytes(d + d);
            byte[] k256 = Encoding.ASCII.GetBytes(d + d + d + "12");
            byte[] k512 = Encoding.ASCII.GetBytes(d + d + d + d + d + d + "1234");
            Equal("RFC SHA1 t=59", "94287082", Totp.Code(k1, "SHA1", 8, 30, 59));
            Equal("RFC SHA256 t=59", "46119246", Totp.Code(k256, "SHA256", 8, 30, 59));
            Equal("RFC SHA512 t=59", "90693936", Totp.Code(k512, "SHA512", 8, 30, 59));
            Equal("RFC SHA1 t=1111111109", "07081804", Totp.Code(k1, "SHA1", 8, 30, 1111111109));
            Equal("RFC SHA1 t=20000000000", "65353130", Totp.Code(k1, "SHA1", 8, 30, 20000000000));

            Equal("base32", d + d, Encoding.ASCII.GetString(Totp.Base32Decode("gezd gnbv-gy3tqojqgezdgnbvgy3tqojq")));
            Equal("segundos restantes", 1, Totp.SecondsLeft(30, 59));

            Account a = Totp.Parse("", "otpauth://totp/Acme:eu%40x.com?secret=GEZDGNBVGY3TQOJQGEZDGNBVGY3TQOJQ&digits=8&period=30&algorithm=SHA1");
            Equal("otpauth nome", "Acme:eu@x.com", a.Name);
            Equal("otpauth código", "94287082", Totp.Code(a, 59));
            Rejects("recusa chave inválida", "x", "abc!1");
            Rejects("recusa chave vazia", "x", "");
            Rejects("recusa sem nome", "", "JBSWY3DPEHPK3PXP");
            Rejects("recusa hotp", "x", "otpauth://hotp/x?secret=JBSWY3DPEHPK3PXP");

            string file = Path.Combine(Path.GetTempPath(), "totptray-test-" + Guid.NewGuid() + ".dat");
            try
            {
                Store s = Store.Open(file);
                s.Accounts.Add(a);
                s.Save();
                s.Save(); // segunda gravação passa pelo File.Replace
                Store again = Store.Open(file);
                Equal("DPAPI ida e volta", "94287082", Totp.Code(again.Accounts[0], 59));
                Equal("chave não fica em texto puro", false,
                    Encoding.UTF8.GetString(File.ReadAllBytes(file)).Contains("GEZDGNBV"));
            }
            finally { File.Delete(file); }

            if (args.Length > 0)
            {
                Native.SetProcessDPIAware();
                TrayContext context = new TrayContext(Store.Demo(), false);
                Render(context.PanelForm, Path.Combine(args[0], "painel.png"));
                Render(context.HoverForm, Path.Combine(args[0], "hover.png"));
                context.ExitThread();
            }

            Console.WriteLine(failures == 0 ? "TUDO OK" : failures + " falha(s)");
            return failures;
        }

        private static void Render(Form form, string path)
        {
            form.Location = new Point(-5000, -5000);
            form.Show();
            using (Bitmap bmp = new Bitmap(form.Width, form.Height))
            {
                form.DrawToBitmap(bmp, new Rectangle(Point.Empty, form.Size));
                bmp.Save(path);
            }
            form.Hide();
        }
    }
}
