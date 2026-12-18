using System;
using System.Diagnostics;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Runtime.InteropServices;
using System.Security.Cryptography;
using System.Text;
using System.Windows;
using System.Windows.Markup;

namespace UtilitySetup {
    public static class Host {
        [DllImport("shell32.dll", CharSet = CharSet.Unicode)]
        private static extern int SetCurrentProcessExplicitAppUserModelID(string appId);

        internal static byte[] Resource(string name) {
            using (var input = typeof(Host).Assembly.GetManifestResourceStream(name))
            using (var result = new MemoryStream()) {
                if (input == null) throw new InvalidDataException(name);
                input.CopyTo(result);
                return result.ToArray();
            }
        }

        private static string Maintenance(string productId) {
            Guid guid;
            if (!Guid.TryParseExact(productId, "D", out guid))
                throw new InvalidDataException("Неизвестный идентификатор установки.");
            var path = Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData),
                "UtilitySetup", guid.ToString("D"), "Maintenance.exe");
            Paths.Check(path);
            return path;
        }

        private static string Worker(Guid token) {
            return Path.Combine(Path.GetTempPath(), "Panel-uninstall-" + token.ToString("N") + ".exe");
        }

        private static void StartRemoval(string self, string productId) {
            if (!Paths.Equal(self, Maintenance(productId))) throw new IOException("Недопустимый путь удаления.");
            Guid token = Guid.NewGuid();
            string worker = Worker(token);
            File.Copy(self, worker, false);
            try {
                string args = String.Format(CultureInfo.InvariantCulture, "--remove-worker {0} {1:N} {2}",
                    productId, token, Process.GetCurrentProcess().Id);
                using (Process.Start(new ProcessStartInfo(worker, args) {
                    WorkingDirectory = Path.GetTempPath(), UseShellExecute = false
                })) { }
            } catch {
                File.Delete(worker);
                throw;
            }
        }

        private static void WaitForParent(string value, string expected) {
            int id;
            if (!Int32.TryParse(value, NumberStyles.None, CultureInfo.InvariantCulture, out id) || id<=0)
                throw new InvalidDataException("Недопустимый идентификатор процесса.");
            Process parent;
            try { parent = Process.GetProcessById(id); } catch (ArgumentException) { return; }
            using (parent) {
                try {
                    if (parent.HasExited || !Paths.Equal(parent.MainModule.FileName, expected)) return;
                    if (!parent.WaitForExit(30000)) throw new IOException("Мастер удаления уже выполняется.");
                } catch (InvalidOperationException) { if (!parent.HasExited) throw; }
            }
        }

        // The worker is mapped until this process exits. Only its generated ASCII
        // filename enters cmd's constant command; user paths are the working directory.
        private static void CleanWorker(Guid token) {
            string file = Path.GetFileName(Worker(token));
            string command = "/d /s /q /v:off /c \"for /l %i in (1,1,20) do @(del /f /q "
                + file + " 2>nul & if not exist " + file
                + " exit /b 0 & \"%SystemRoot%\\System32\\ping.exe\" -n 2 127.0.0.1 >nul)\"";
            using (Process.Start(new ProcessStartInfo(Path.Combine(Environment.SystemDirectory,"cmd.exe"), command) {
                WorkingDirectory=Path.GetTempPath(), CreateNoWindow=true, UseShellExecute=false
            })) { }
        }

        private static void Verify(Package package, string xaml, byte[] logo) {
            var window = (Window)XamlReader.Parse(xaml);
            PanelUI.Feedback.Install(window.Resources);
            using(var icons=new MemoryStream(Resource("logo.ico"))) {
                var decoder=new System.Windows.Media.Imaging.IconBitmapDecoder(icons,
                    System.Windows.Media.Imaging.BitmapCreateOptions.PreservePixelFormat,
                    System.Windows.Media.Imaging.BitmapCacheOption.OnLoad);
                if(!decoder.Frames.Any(f=>f.PixelWidth==16) || !decoder.Frames.Any(f=>f.PixelWidth==256))
                    throw new InvalidDataException("Missing brand icon sizes");
                using(var source=new MemoryStream(logo)){
                    var actual=System.Windows.Media.Imaging.BitmapFrame.Create(source,System.Windows.Media.Imaging.BitmapCreateOptions.PreservePixelFormat,System.Windows.Media.Imaging.BitmapCacheOption.OnLoad);
                    window.Icon=PanelUI.Brand.ShellIcon(actual);
                    if(((System.Windows.Media.Imaging.BitmapSource)window.Icon).PixelWidth!=278)throw new InvalidDataException("Incorrect wizard icon");
                }
            }
            var body=(System.Windows.Controls.StackPanel)window.FindName("Body");
            body.Children.Add(new System.Windows.Controls.CheckBox());
            body.Children.Add(new System.Windows.Controls.RadioButton());
            window.Measure(new Size(744,548));
            foreach(System.Windows.Controls.Control field in body.Children) {
                field.ApplyTemplate();
                if(field.Template.FindName("Halo",field)==null)throw new InvalidDataException("Choice template missing");
            }
            if (window.FindName("Next")==null || logo.Length<8 || logo[0]!=137) throw new InvalidDataException("Ресурсы мастера повреждены.");
            window.Close();
            using (var stream = package.Stream())
            using (var zip = new System.IO.Compression.ZipArchive(stream,System.IO.Compression.ZipArchiveMode.Read)) {
                foreach (var item in package.Product.files) {
                    using (var input = zip.GetEntry("app/"+item.path).Open())
                    using (var hash = SHA256.Create()) {
                        var actual = BitConverter.ToString(hash.ComputeHash(input)).Replace("-","");
                        if (!String.Equals(actual,item.sha256,StringComparison.OrdinalIgnoreCase)) throw new InvalidDataException(item.path);
                    }
                }
            }
        }

        [STAThread]
        public static int Main(string[] args) {
            Guid cleanup = Guid.Empty;
            bool verify = args.Length==1 && args[0]=="--verify-build";
            try {
                string self=typeof(Host).Assembly.Location;
                var package=Package.Embedded();
                string id=package.Product.Key;
                SetCurrentProcessExplicitAppUserModelID("UtilitySetup."+Guid.Parse(id).ToString("N"));
                if (args.Length==1 && args[0]=="--uninstall") {
                    StartRemoval(self,id);
                    return 0;
                }
                bool remove=args.Length==4 && args[0]=="--remove-worker";
                if (remove) {
                    Guid token;
                    if (args[1]!=id || !Guid.TryParseExact(args[2],"N",out token) || !Paths.Equal(self,Worker(token)))
                        throw new InvalidDataException("Недопустимый запрос удаления.");
                    cleanup=token;
                    string origin=Maintenance(id);
                    WaitForParent(args[3], origin);
                    if (!String.Equals(Paths.Hash(self),Paths.Hash(origin),StringComparison.OrdinalIgnoreCase))
                        throw new IOException("Версия мастера изменилась. Откройте удаление повторно.");
                    self=origin;
                } else if (args.Length!=0 && !verify) throw new InvalidDataException("Неизвестный параметр.");
                string xaml=Encoding.UTF8.GetString(Resource("window.xaml")).TrimStart('\uFEFF');
                byte[] logo=Resource("logo.png");
                if (verify) Verify(package,xaml,logo);
                else Wizard.Run(self,remove,xaml,logo);
                return 0;
            } catch (Exception error) {
                if (verify) Console.Error.WriteLine(error);
                else PanelUI.Notice.Show(null,"5qdPanel",error.Message,"OK",null);
                return 1;
            } finally {
                if (cleanup!=Guid.Empty) { try { CleanWorker(cleanup); } catch (System.ComponentModel.Win32Exception) { } }
            }
        }
    }
}
