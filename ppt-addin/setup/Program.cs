using System;
using System.Diagnostics;
using System.IO;
using System.Linq;
using System.Reflection;
using System.Windows.Forms;
using Microsoft.Win32;

namespace IconShapes.Setup
{
    internal static class Program
    {
        private const string Caption = "图标形状系列";
        private const string Classes = @"Software\Classes\";
        private const string PowerPoint = @"Software\Microsoft\Office\PowerPoint\Addins\" + RegistrationIds.AddInProgId;
        private const string Dll = "IconShapes.dll";
        private static readonly string Target = Path.Combine(Environment.GetFolderPath(
            Environment.SpecialFolder.LocalApplicationData), "IconShapes", "addin");
        private static readonly RegistryView[] Views = Environment.Is64BitOperatingSystem
            ? new[] { RegistryView.Registry32, RegistryView.Registry64 }
            : new[] { RegistryView.Registry32 };

        [STAThread]
        private static int Main(string[] args)
        {
            try
            {
                var remove = args.Length == 1 && string.Equals(args[0], "--uninstall", StringComparison.OrdinalIgnoreCase);
                if (args.Length != 0 && !remove) throw new ArgumentException("可用参数：--uninstall");
                EnsurePowerPointClosed();

                if (remove)
                {
                    if (MessageBox.Show("卸载当前 Windows 用户的插件？本地素材库将保留。", Caption,
                        MessageBoxButtons.OKCancel, MessageBoxIcon.Question) != DialogResult.OK) return 0;
                    Uninstall();
                    MessageBox.Show("插件已卸载，本地素材库已保留。", Caption);
                    return 0;
                }

                EnsureFramework();
                var source = Path.Combine(AppDomain.CurrentDomain.BaseDirectory, Dll);
                if (!File.Exists(source)) throw new FileNotFoundException("请先完整解压安装包。", Dll);
                if (MessageBox.Show("为当前 Windows 用户安装图标形状系列 PowerPoint 插件？", Caption,
                    MessageBoxButtons.OKCancel, MessageBoxIcon.Question) != DialogResult.OK) return 0;
                Install(source);
                MessageBox.Show("安装完成。请启动 PowerPoint，打开演示文稿，再选择「图标形状系列」选项卡。", Caption);
                return 0;
            }
            catch (Exception ex)
            {
                MessageBox.Show(ex.Message, Caption, MessageBoxButtons.OK, MessageBoxIcon.Error);
                return 1;
            }
        }

        private static void EnsureFramework()
        {
            using (var machine = RegistryKey.OpenBaseKey(RegistryHive.LocalMachine, RegistryView.Registry32))
            using (var framework = machine.OpenSubKey(@"SOFTWARE\Microsoft\NET Framework Setup\NDP\v4\Full"))
                if (!(framework?.GetValue("Release") is int release) || release < 528040)
                    throw new InvalidOperationException("请先安装 .NET Framework 4.8 或更高版本。");
        }

        private static void EnsurePowerPointClosed()
        {
            var currentSession = Process.GetCurrentProcess().SessionId;
            var processes = Process.GetProcessesByName("POWERPNT");
            try
            {
                if (processes.Any(process => process.SessionId == currentSession))
                    throw new InvalidOperationException("请先保存文稿并退出 PowerPoint，再运行安装程序。");
            }
            finally { foreach (var process in processes) process.Dispose(); }
        }

        private static void Install(string source)
        {
            var identity = AssemblyName.GetAssemblyName(source);
            if (identity.Name != "IconShapes") throw new InvalidDataException("安装包的插件程序集标识无效。");
            Directory.CreateDirectory(Target);
            var destination = Path.Combine(Target, Dll);
            File.Copy(source, destination, true);
            var codeBase = new Uri(destination).AbsoluteUri;
            foreach (var view in Views)
            {
                using (var user = RegistryKey.OpenBaseKey(RegistryHive.CurrentUser, view))
                {
                    RegisterClass(user, identity, codeBase, RegistrationIds.AddInGuid,
                        RegistrationIds.AddInClass, RegistrationIds.AddInProgId, false);
                    RegisterClass(user, identity, codeBase, RegistrationIds.PaneGuid,
                        RegistrationIds.PaneClass, RegistrationIds.PaneProgId, true);
                    using (var entry = user.CreateSubKey(PowerPoint))
                    {
                        entry.SetValue("FriendlyName", Caption);
                        entry.SetValue("Description", "在 PowerPoint 中收藏、管理和复用图标、形状、母版和模板。");
                        entry.SetValue("LoadBehavior", 3, RegistryValueKind.DWord);
                    }
                }
            }
        }

        private static void RegisterClass(RegistryKey user, AssemblyName identity, string codeBase,
            string guid, string type, string progId, bool control)
        {
            var clsid = "{" + guid + "}";
            using (var registration = user.CreateSubKey(Classes + @"CLSID\" + clsid))
            {
                registration.SetValue("", type);
                using (registration.CreateSubKey("Programmable")) { }
                SetDefault(registration, "ProgId", progId);
                using (var server = registration.CreateSubKey("InprocServer32"))
                {
                    server.SetValue("", "mscoree.dll");
                    server.SetValue("ThreadingModel", "Both");
                    SetAssembly(server, identity, type, codeBase);
                    using (var version = server.CreateSubKey(identity.Version.ToString()))
                        SetAssembly(version, identity, type, codeBase);
                }
                using (registration.CreateSubKey(@"Implemented Categories\{62C8FE65-4EBB-45E7-B440-6E39B2CDBF29}")) { }
                if (control)
                {
                    using (registration.CreateSubKey("Control")) { }
                    SetDefault(registration, @"MiscStatus\1", "131456");
                }
            }
            using (var prog = user.CreateSubKey(Classes + progId))
            {
                prog.SetValue("", type);
                SetDefault(prog, "CLSID", clsid);
            }
        }

        private static void SetAssembly(RegistryKey key, AssemblyName identity, string type, string codeBase)
        {
            key.SetValue("Class", type);
            key.SetValue("Assembly", identity.FullName);
            key.SetValue("RuntimeVersion", "v4.0.30319");
            key.SetValue("CodeBase", codeBase);
        }

        private static void SetDefault(RegistryKey root, string path, string value)
        {
            using (var key = root.CreateSubKey(path)) key.SetValue("", value);
        }

        private static void Uninstall()
        {
            foreach (var view in Views)
            {
                using (var user = RegistryKey.OpenBaseKey(RegistryHive.CurrentUser, view))
                {
                    user.DeleteSubKeyTree(PowerPoint, false);
                    RemoveClass(user, RegistrationIds.AddInGuid, RegistrationIds.AddInProgId);
                    RemoveClass(user, RegistrationIds.PaneGuid, RegistrationIds.PaneProgId);
                }
            }
            File.Delete(Path.Combine(Target, Dll));
        }

        private static void RemoveClass(RegistryKey user, string guid, string progId)
        {
            user.DeleteSubKeyTree(Classes + @"CLSID\{" + guid + "}", false);
            user.DeleteSubKeyTree(Classes + progId, false);
        }
    }
}
