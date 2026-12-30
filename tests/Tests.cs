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

            Native.SetProcessDPIAware();
            foreach (Palette p in new[] { Palette.Light, Palette.Dark })
            {
                string theme = p == Palette.Light ? "claro" : "escuro";
                foreach (Color back in new[] { p.Sheet, p.Raised })
                    foreach (Color fore in new[] { p.Ink, p.Muted, p.Active, p.Red })
                        Equal("contraste " + theme + " " + fore.Name + " em " + back.Name, true, Contrast(fore, back) >= 4.5);
                Equal("contraste " + theme + " botão", true, Contrast(p.OnActive, p.Active) >= 4.5);
            }

            using (CodeList list = new CodeList { Interactive = true })
            {
                Store demo = Store.Demo();
                Account chosen = null;
                list.CopyRequested += delegate(Account x) { chosen = x; };
                list.SetItems(demo.Accounts);
                list.CopyCurrent();
                Equal("Enter sem seleção não copia", null, chosen);
                list.MoveCurrent(1);
                list.MoveCurrent(1);
                list.CopyCurrent();
                Equal("seta e Enter copiam a segunda conta", demo.Accounts[1], chosen);
                for (int i = 0; i < 9; i++) list.MoveCurrent(1);
                list.CopyCurrent();
                Equal("seta para na última conta", demo.Accounts[3], chosen);
                for (int i = 0; i < 9; i++) list.MoveCurrent(-1);
                list.CopyCurrent();
                Equal("seta para na primeira conta", demo.Accounts[0], chosen);
                list.SetItems(demo.Accounts);
                list.CopyCurrent();
                Equal("favoritar não perde a seleção", demo.Accounts[0], chosen);
            }

            using (AddForm form = new AddForm())
            {
                form.Fill("GitHub", "abc!1");
                Equal("chave inválida não salva", false, form.TrySave());
                Equal("erro aparece no formulário", true, form.ErrorText.StartsWith("Chave inválida"));
                form.Fill("GitHub", "JBSWY3DPEHPK3PXP");
                Equal("chave válida salva", true, form.TrySave());
                Equal("erro some", "", form.ErrorText);
                Equal("conta criada", "GitHub", form.Result.Name);
            }

            if (args.Length > 0)
                foreach (Palette p in new[] { Palette.Light, Palette.Dark })
                {
                    string suffix = p == Palette.Light ? "-claro.png" : "-escuro.png";
                    Ui.Force(p);
                    Store demo = Store.Demo();
                    TrayContext context = new TrayContext(demo, false);
                    context.PanelList.MoveCurrent(1);
                    context.PanelList.ShowCopied(demo.Accounts[0]);
                    Render(context.PanelForm, Path.Combine(args[0], "painel" + suffix));
                    Render(context.HoverForm, Path.Combine(args[0], "hover" + suffix));
                    demo.Accounts.Clear();
                    context.LayoutForms();
                    Render(context.PanelForm, Path.Combine(args[0], "vazio" + suffix));
                    for (int i = 0; i < 12; i++) demo.Accounts.AddRange(Store.Demo().Accounts.GetRange(0, 1));
                    context.LayoutForms();
                    Render(context.PanelForm, Path.Combine(args[0], "rolagem" + suffix));
                    context.ExitThread();
                    using (AddForm form = new AddForm())
                    {
                        form.Fill("GitHub", "abc!1");
                        form.TrySave();
                        Render(form, Path.Combine(args[0], "adicionar" + suffix));
                    }
                }

            Console.WriteLine(failures == 0 ? "TUDO OK" : failures + " falha(s)");
            return failures;
        }

        // Razão de contraste do WCAG 2.
        private static double Contrast(Color a, Color b)
        {
            double x = Luminance(a), y = Luminance(b);
            return (Math.Max(x, y) + 0.05) / (Math.Min(x, y) + 0.05);
        }

        private static double Luminance(Color c)
        {
            return 0.2126 * Linear(c.R) + 0.7152 * Linear(c.G) + 0.0722 * Linear(c.B);
        }

        private static double Linear(byte channel)
        {
            double v = channel / 255.0;
            return v <= 0.03928 ? v / 12.92 : Math.Pow((v + 0.055) / 1.055, 2.4);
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
