using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.IO;
using System.IO.Compression;
using System.Linq;
using System.Net;
using System.Reflection;
using System.Security.Cryptography;
using System.Text;
using System.Text.RegularExpressions;
using System.Threading.Tasks;
using System.Web.Script.Serialization;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Markup;
using System.Windows.Media;
using System.Windows.Media.Imaging;
using Microsoft.Win32;

[assembly: AssemblyTitle("Pathogenic Viet Hoa Installer")]
[assembly: AssemblyDescription("Bo cai dat Viet hoa Tieng Viet cho game Pathogenic")]
[assembly: AssemblyProduct("Pathogenic Viet Hoa")]
[assembly: AssemblyCopyright("Copyright © Trần Thanh Duy")]
[assembly: AssemblyVersion("1.2.0.0")]
[assembly: AssemblyFileVersion("1.2.0.0")]

namespace PathogenicVietHoaInstaller
{
    class UpdateConfig
    {
        public string Version = "1.1.0";
        public string VersionCheckUrl = "";
    }

    class RemoteVersionInfo
    {
        public string LatestVersion = "";
        public string MinRequiredVersion = "";
        public bool ForceUpdate = true;
        public string Changelog = "";
        public string ModZipUrl = "";
        public string ModZipSha256 = "";
        public string WindowsDownloadUrl = "";
        public string ReleasePageUrl = "";
    }

    static class VersionHelper
    {
        public static int Compare(string a, string b)
        {
            if (string.IsNullOrWhiteSpace(a)) a = "0.0.0";
            if (string.IsNullOrWhiteSpace(b)) b = "0.0.0";
            var pa = a.Trim().TrimStart('v', 'V').Split('.');
            var pb = b.Trim().TrimStart('v', 'V').Split('.');
            int n = Math.Max(pa.Length, pb.Length);
            for (int i = 0; i < n; i++)
            {
                int va = 0, vb = 0;
                if (i < pa.Length) int.TryParse(pa[i], out va);
                if (i < pb.Length) int.TryParse(pb[i], out vb);
                if (va != vb) return va < vb ? -1 : 1;
            }
            return 0;
        }

        public static UpdateConfig LoadBundledConfig()
        {
            var cfg = new UpdateConfig();
            try
            {
                using (Stream s = Assembly.GetExecutingAssembly().GetManifestResourceStream(Program.ResourceConfig))
                {
                    if (s == null) return cfg;
                    using (var sr = new StreamReader(s, Encoding.UTF8))
                    {
                        var ser = new JavaScriptSerializer();
                        var d = ser.Deserialize<Dictionary<string, object>>(sr.ReadToEnd());
                        if (d != null)
                        {
                            if (d.ContainsKey("version")) cfg.Version = Convert.ToString(d["version"]);
                            if (d.ContainsKey("version_check_url")) cfg.VersionCheckUrl = Convert.ToString(d["version_check_url"]);
                        }
                    }
                }
            }
            catch { }
            return cfg;
        }

        public static string ReadInstalledModVersion(string gameDir)
        {
            try
            {
                string zipPath = Path.Combine(gameDir, "mods", Program.ModFileName);
                if (!File.Exists(zipPath)) return "";
                using (var fs = new FileStream(zipPath, FileMode.Open, FileAccess.Read, FileShare.ReadWrite))
                using (var zf = new ZipArchive(fs, ZipArchiveMode.Read))
                {
                    var entry = zf.GetEntry("mods-unpacked/" + Program.ModId + "/manifest.json");
                    if (entry == null) return "1.0.0";
                    using (var sr = new StreamReader(entry.Open(), Encoding.UTF8))
                    {
                        var ser = new JavaScriptSerializer();
                        var d = ser.Deserialize<Dictionary<string, object>>(sr.ReadToEnd());
                        if (d != null && d.ContainsKey("version_number"))
                            return Convert.ToString(d["version_number"]);
                    }
                }
                return "1.0.0";
            }
            catch
            {
                return "1.0.0";
            }
        }

        public static string AppendCacheBuster(string url)
        {
            if (string.IsNullOrWhiteSpace(url)) return url;
            long ts = (long)(DateTime.UtcNow - new DateTime(1970, 1, 1, 0, 0, 0, DateTimeKind.Utc)).TotalSeconds;
            return url + (url.Contains("?") ? "&" : "?") + "t=" + ts;
        }

        public static RemoteVersionInfo FetchRemoteVersion(string url)
        {
            if (string.IsNullOrWhiteSpace(url)) return null;
            try
            {
                ServicePointManager.SecurityProtocol = (SecurityProtocolType)3072 | SecurityProtocolType.Tls12;
                var req = (HttpWebRequest)WebRequest.Create(AppendCacheBuster(url));
                req.Timeout = 4500;
                req.ReadWriteTimeout = 4500;
                req.Headers.Add("Cache-Control", "no-cache");
                req.UserAgent = "PathogenicVietHoaInstaller/1.2.0";
                using (var resp = (HttpWebResponse)req.GetResponse())
                using (var sr = new StreamReader(resp.GetResponseStream(), Encoding.UTF8))
                {
                    var ser = new JavaScriptSerializer();
                    var d = ser.Deserialize<Dictionary<string, object>>(sr.ReadToEnd());
                    if (d == null) return null;
                    var info = new RemoteVersionInfo();
                    if (d.ContainsKey("latest_version")) info.LatestVersion = Convert.ToString(d["latest_version"]);
                    if (d.ContainsKey("min_required_version")) info.MinRequiredVersion = Convert.ToString(d["min_required_version"]);
                    if (d.ContainsKey("force_update")) info.ForceUpdate = Convert.ToBoolean(d["force_update"]);
                    if (d.ContainsKey("changelog")) info.Changelog = Convert.ToString(d["changelog"]);
                    if (d.ContainsKey("mod_zip_url")) info.ModZipUrl = Convert.ToString(d["mod_zip_url"]);
                    if (d.ContainsKey("mod_zip_sha256")) info.ModZipSha256 = Convert.ToString(d["mod_zip_sha256"]);
                    if (d.ContainsKey("windows_download_url")) info.WindowsDownloadUrl = Convert.ToString(d["windows_download_url"]);
                    if (d.ContainsKey("release_page_url")) info.ReleasePageUrl = Convert.ToString(d["release_page_url"]);
                    return string.IsNullOrWhiteSpace(info.LatestVersion) ? null : info;
                }
            }
            catch
            {
                return null;
            }
        }

        public static string ComputeSha256Hex(byte[] bytes)
        {
            using (var sha = SHA256.Create())
            {
                var hash = sha.ComputeHash(bytes);
                var sb = new StringBuilder(hash.Length * 2);
                foreach (byte b in hash) sb.Append(b.ToString("X2"));
                return sb.ToString();
            }
        }
    }

    static class Program
    {
        internal const string ModId = "bryan-vietnamese";
        internal const string ModFileName = "bryan-vietnamese.zip";
        internal const string ResourceMod = "bryan-vietnamese.zip";
        internal const string ResourceConfig = "update_config.json";
        internal const string ResourceLogo = "logo_banner.png";
        internal const string ResourceCardIcon = "icon_card.png";
        internal const string SteamAppId = "3808690";

        [STAThread]
        static int Main(string[] args)
        {
            if (args != null && args.Length > 0)
            {
                if (string.Equals(args[0], "--detect", StringComparison.OrdinalIgnoreCase))
                {
                    string found = GameLocator.AutoDetect();
                    Console.WriteLine(string.IsNullOrEmpty(found) ? "NOT_FOUND" : found);
                    return string.IsNullOrEmpty(found) ? 1 : 0;
                }
                if (string.Equals(args[0], "--install", StringComparison.OrdinalIgnoreCase) && args.Length >= 2)
                {
                    string err;
                    bool ok = ModInstaller.Install(args[1], false, null, out err);
                    Console.WriteLine(ok ? "OK" : ("ERROR: " + err));
                    return ok ? 0 : 1;
                }
            }

            var app = new Application();
            var controller = new LauncherController();
            app.Run(controller.Window);
            return 0;
        }
    }

    static class GameLocator
    {
        public static string NormalizeGameDir(string rawPath)
        {
            if (string.IsNullOrWhiteSpace(rawPath))
                return string.Empty;

            string p = rawPath.Trim().Trim('"');
            try
            {
                if (File.Exists(p))
                    p = Path.GetDirectoryName(p);

                if (!Directory.Exists(p))
                    return p;

                if (IsValidGameDir(p))
                    return p;

                string parent = Path.GetDirectoryName(p.TrimEnd(Path.DirectorySeparatorChar, Path.AltDirectorySeparatorChar));
                if (!string.IsNullOrEmpty(parent) && IsValidGameDir(parent))
                    return parent;
            }
            catch { }

            return p;
        }

        public static bool IsValidGameDir(string dir)
        {
            if (string.IsNullOrWhiteSpace(dir) || !Directory.Exists(dir))
                return false;
            return File.Exists(Path.Combine(dir, "pathogenic.exe"))
                && File.Exists(Path.Combine(dir, "pathogenic.pck"));
        }

        public static bool IsModInstalled(string dir)
        {
            if (!IsValidGameDir(dir))
                return false;
            return File.Exists(Path.Combine(dir, "mods", Program.ModFileName));
        }

        public static string AutoDetect()
        {
            var candidates = new List<string>();
            var steamRoots = new HashSet<string>(StringComparer.OrdinalIgnoreCase);

            TryAddRegistrySteamPath(Registry.CurrentUser, @"Software\Valve\Steam", "SteamPath", steamRoots);
            TryAddRegistrySteamPath(Registry.LocalMachine, @"SOFTWARE\WOW6432Node\Valve\Steam", "InstallPath", steamRoots);
            TryAddRegistrySteamPath(Registry.LocalMachine, @"SOFTWARE\Valve\Steam", "InstallPath", steamRoots);

            foreach (string root in steamRoots.ToList())
            {
                candidates.Add(Path.Combine(root, "steamapps", "common", "Pathogenic"));
                string vdf = Path.Combine(root, "steamapps", "libraryfolders.vdf");
                if (File.Exists(vdf))
                {
                    try
                    {
                        string content = File.ReadAllText(vdf, Encoding.UTF8);
                        foreach (Match m in Regex.Matches(content, "\"path\"\\s+\"([^\"]+)\"", RegexOptions.IgnoreCase))
                        {
                            string libPath = m.Groups[1].Value.Replace(@"\\", @"\");
                            candidates.Add(Path.Combine(libPath, "steamapps", "common", "Pathogenic"));
                        }
                    }
                    catch { }
                }
            }

            try
            {
                foreach (DriveInfo drive in DriveInfo.GetDrives())
                {
                    if (drive.DriveType != DriveType.Fixed || !drive.IsReady)
                        continue;
                    string r = drive.RootDirectory.FullName;
                    candidates.Add(Path.Combine(r, "Steam", "steamapps", "common", "Pathogenic"));
                    candidates.Add(Path.Combine(r, "SteamLibrary", "steamapps", "common", "Pathogenic"));
                    candidates.Add(Path.Combine(r, "Program Files (x86)", "Steam", "steamapps", "common", "Pathogenic"));
                    candidates.Add(Path.Combine(r, "Program Files", "Steam", "steamapps", "common", "Pathogenic"));
                    candidates.Add(Path.Combine(r, "Games", "Steam", "steamapps", "common", "Pathogenic"));
                    candidates.Add(Path.Combine(r, "Games", "Pathogenic"));
                }
            }
            catch { }

            foreach (string dir in candidates.Distinct(StringComparer.OrdinalIgnoreCase))
            {
                if (IsValidGameDir(dir))
                    return dir;
            }

            return string.Empty;
        }

        private static void TryAddRegistrySteamPath(RegistryKey hive, string subKey, string valueName, HashSet<string> roots)
        {
            try
            {
                using (var key = hive.OpenSubKey(subKey))
                {
                    if (key == null) return;
                    var val = key.GetValue(valueName) as string;
                    if (!string.IsNullOrWhiteSpace(val))
                    {
                        string clean = val.Replace('/', Path.DirectorySeparatorChar);
                        if (Directory.Exists(clean))
                            roots.Add(clean);
                    }
                }
            }
            catch { }
        }
    }

    static class ModInstaller
    {
        public static bool IsGameRunning()
        {
            try { return Process.GetProcessesByName("pathogenic").Length > 0; }
            catch { return false; }
        }

        public static bool Install(string gameDir, bool updateModProfile, byte[] overrideModBytes, out string error)
        {
            error = null;
            string cleanDir = GameLocator.NormalizeGameDir(gameDir);
            if (!GameLocator.IsValidGameDir(cleanDir))
            {
                error = "Không tìm thấy pathogenic.exe và pathogenic.pck trong thư mục đã chọn.";
                return false;
            }

            try
            {
                string modsDir = Path.Combine(cleanDir, "mods");
                Directory.CreateDirectory(modsDir);

                string destZip = Path.Combine(modsDir, Program.ModFileName);
                if (overrideModBytes != null && overrideModBytes.Length > 0)
                {
                    File.WriteAllBytes(destZip, overrideModBytes);
                }
                else
                {
                    using (Stream resStream = Assembly.GetExecutingAssembly().GetManifestResourceStream(Program.ResourceMod))
                    {
                        if (resStream == null)
                        {
                            error = "Lỗi gói cài đặt: không tìm thấy dữ liệu bản dịch tích hợp.";
                            return false;
                        }
                        using (var fs = new FileStream(destZip, FileMode.Create, FileAccess.Write, FileShare.None))
                        {
                            resStream.CopyTo(fs);
                        }
                    }
                }

                if (updateModProfile)
                    EnsureModEnabledInProfile(destZip);

                return true;
            }
            catch (UnauthorizedAccessException)
            {
                error = "Không có quyền ghi vào thư mục game. Hãy chuột phải vào file cài đặt và chọn \"Run as administrator\".";
                return false;
            }
            catch (Exception ex)
            {
                error = ex.Message;
                return false;
            }
        }

        public static bool Uninstall(string gameDir, out string error)
        {
            error = null;
            string cleanDir = GameLocator.NormalizeGameDir(gameDir);
            if (!GameLocator.IsValidGameDir(cleanDir))
            {
                error = "Thư mục game không hợp lệ.";
                return false;
            }

            try
            {
                string destZip = Path.Combine(cleanDir, "mods", Program.ModFileName);
                if (File.Exists(destZip))
                    File.Delete(destZip);
                return true;
            }
            catch (Exception ex)
            {
                error = ex.Message;
                return false;
            }
        }

        private static void EnsureModEnabledInProfile(string destZipPath)
        {
            try
            {
                string appData = Environment.GetFolderPath(Environment.SpecialFolder.ApplicationData);
                string profileFile = Path.Combine(appData, "Godot", "app_userdata", "Pathogenic", "mod_user_profiles.json");
                if (!File.Exists(profileFile))
                    return;

                string raw = File.ReadAllText(profileFile, Encoding.UTF8);
                var serializer = new JavaScriptSerializer();
                var root = serializer.Deserialize<Dictionary<string, object>>(raw);
                if (root == null) return;

                string currentProfile = root.ContainsKey("current_profile") ? Convert.ToString(root["current_profile"]) : "default";
                var profiles = root.ContainsKey("profiles") ? root["profiles"] as Dictionary<string, object> : null;
                if (profiles == null || !profiles.ContainsKey(currentProfile)) return;

                var profileObj = profiles[currentProfile] as Dictionary<string, object>;
                if (profileObj == null) return;

                var modList = profileObj.ContainsKey("mod_list") ? profileObj["mod_list"] as Dictionary<string, object> : null;
                if (modList == null)
                {
                    modList = new Dictionary<string, object>();
                    profileObj["mod_list"] = modList;
                }

                modList[Program.ModId] = new Dictionary<string, object>
                {
                    { "is_active", true },
                    { "zip_path", destZipPath.Replace('\\', '/') }
                };

                File.WriteAllText(profileFile, serializer.Serialize(root), new UTF8Encoding(false));
            }
            catch { }
        }
    }

    class LauncherController
    {
        public Window Window { get; private set; }

        private readonly UpdateConfig _config;
        private RemoteVersionInfo _remoteUpdate = null;
        private bool _forceRemoteUpdate = false;
        private bool _checkingRemote = false;
        private bool _busy = false;

        private TextBox _txtPath;
        private TextBlock _versionBadgeText;
        private TextBlock _footerRightText;
        private Border _statusPill;
        private System.Windows.Shapes.Ellipse _statusDot;
        private TextBlock _statusText;
        private Button _btnInstall;
        private Button _btnUninstall;
        private Button _btnLaunch;
        private Button _btnOpenMods;
        private Border _toastBanner;
        private TextBlock _toastText;

        private const string WindowXaml = @"
<Window xmlns='http://schemas.microsoft.com/winfx/2006/xaml/presentation'
        xmlns:x='http://schemas.microsoft.com/winfx/2006/xaml'
        Title='Pathogenic — Bộ Cài Việt Hóa'
        Width='710'
        SizeToContent='Height'
        WindowStartupLocation='CenterScreen'
        WindowStyle='None'
        AllowsTransparency='True'
        Background='Transparent'
        ResizeMode='CanMinimize'
        AllowDrop='True'
        UseLayoutRounding='True'
        SnapsToDevicePixels='True'
        TextOptions.TextFormattingMode='Display'
        TextOptions.TextRenderingMode='ClearType'
        FontFamily='Segoe UI'>

    <Window.Resources>
        <Style x:Key='WinCtrlBtn' TargetType='Button'>
            <Setter Property='Width' Value='34'/>
            <Setter Property='Height' Value='28'/>
            <Setter Property='Background' Value='Transparent'/>
            <Setter Property='Foreground' Value='#94A3B8'/>
            <Setter Property='FontSize' Value='12'/>
            <Setter Property='Cursor' Value='Hand'/>
            <Setter Property='Template'>
                <Setter.Value>
                    <ControlTemplate TargetType='Button'>
                        <Border x:Name='bd' Background='{TemplateBinding Background}' CornerRadius='6'>
                            <ContentPresenter HorizontalAlignment='Center' VerticalAlignment='Center'/>
                        </Border>
                        <ControlTemplate.Triggers>
                            <Trigger Property='IsMouseOver' Value='True'>
                                <Setter TargetName='bd' Property='Background' Value='#1E293B'/>
                                <Setter Property='Foreground' Value='#F8FAFC'/>
                            </Trigger>
                        </ControlTemplate.Triggers>
                    </ControlTemplate>
                </Setter.Value>
            </Setter>
        </Style>

        <Style x:Key='CloseBtn' TargetType='Button' BasedOn='{StaticResource WinCtrlBtn}'>
            <Setter Property='Template'>
                <Setter.Value>
                    <ControlTemplate TargetType='Button'>
                        <Border x:Name='bd' Background='{TemplateBinding Background}' CornerRadius='6'>
                            <ContentPresenter HorizontalAlignment='Center' VerticalAlignment='Center'/>
                        </Border>
                        <ControlTemplate.Triggers>
                            <Trigger Property='IsMouseOver' Value='True'>
                                <Setter TargetName='bd' Property='Background' Value='#DC2626'/>
                                <Setter Property='Foreground' Value='#FFFFFF'/>
                            </Trigger>
                        </ControlTemplate.Triggers>
                    </ControlTemplate>
                </Setter.Value>
            </Setter>
        </Style>

        <Style x:Key='PrimaryBtn' TargetType='Button'>
            <Setter Property='Height' Value='46'/>
            <Setter Property='Foreground' Value='#052E16'/>
            <Setter Property='FontSize' Value='14'/>
            <Setter Property='FontWeight' Value='Bold'/>
            <Setter Property='Cursor' Value='Hand'/>
            <Setter Property='Template'>
                <Setter.Value>
                    <ControlTemplate TargetType='Button'>
                        <Border x:Name='bd' CornerRadius='10' BorderThickness='1' BorderBrush='#4ADE80'>
                            <Border.Background>
                                <LinearGradientBrush StartPoint='0,0' EndPoint='1,0'>
                                    <GradientStop Color='#22C55E' Offset='0'/>
                                    <GradientStop Color='#10B981' Offset='1'/>
                                </LinearGradientBrush>
                            </Border.Background>
                            <Border.Effect>
                                <DropShadowEffect Color='#22C55E' BlurRadius='16' ShadowDepth='0' Opacity='0.35'/>
                            </Border.Effect>
                            <ContentPresenter HorizontalAlignment='Center' VerticalAlignment='Center' Margin='18,0'/>
                        </Border>
                        <ControlTemplate.Triggers>
                            <Trigger Property='IsMouseOver' Value='True'>
                                <Setter TargetName='bd' Property='Background'>
                                    <Setter.Value>
                                        <LinearGradientBrush StartPoint='0,0' EndPoint='1,0'>
                                            <GradientStop Color='#4ADE80' Offset='0'/>
                                            <GradientStop Color='#2DD4BF' Offset='1'/>
                                        </LinearGradientBrush>
                                    </Setter.Value>
                                </Setter>
                            </Trigger>
                            <Trigger Property='IsPressed' Value='True'>
                                <Setter TargetName='bd' Property='Opacity' Value='0.88'/>
                            </Trigger>
                            <Trigger Property='IsEnabled' Value='False'>
                                <Setter TargetName='bd' Property='Background' Value='#1E293B'/>
                                <Setter TargetName='bd' Property='BorderBrush' Value='#334155'/>
                                <Setter TargetName='bd' Property='Effect' Value='{x:Null}'/>
                                <Setter Property='Foreground' Value='#64748B'/>
                                <Setter Property='Cursor' Value='Arrow'/>
                            </Trigger>
                        </ControlTemplate.Triggers>
                    </ControlTemplate>
                </Setter.Value>
            </Setter>
        </Style>

        <Style x:Key='SecondaryBtn' TargetType='Button'>
            <Setter Property='Height' Value='46'/>
            <Setter Property='Foreground' Value='#E2E8F0'/>
            <Setter Property='FontSize' Value='13'/>
            <Setter Property='FontWeight' Value='SemiBold'/>
            <Setter Property='Cursor' Value='Hand'/>
            <Setter Property='Template'>
                <Setter.Value>
                    <ControlTemplate TargetType='Button'>
                        <Border x:Name='bd' Background='#182234' BorderBrush='#2D3D56' BorderThickness='1' CornerRadius='10'>
                            <ContentPresenter HorizontalAlignment='Center' VerticalAlignment='Center' Margin='16,0'/>
                        </Border>
                        <ControlTemplate.Triggers>
                            <Trigger Property='IsMouseOver' Value='True'>
                                <Setter TargetName='bd' Property='Background' Value='#223049'/>
                                <Setter TargetName='bd' Property='BorderBrush' Value='#475569'/>
                            </Trigger>
                            <Trigger Property='IsEnabled' Value='False'>
                                <Setter TargetName='bd' Property='Background' Value='#111827'/>
                                <Setter TargetName='bd' Property='BorderBrush' Value='#1F2937'/>
                                <Setter Property='Foreground' Value='#475569'/>
                                <Setter Property='Cursor' Value='Arrow'/>
                            </Trigger>
                        </ControlTemplate.Triggers>
                    </ControlTemplate>
                </Setter.Value>
            </Setter>
        </Style>

        <Style x:Key='DangerOutlineBtn' TargetType='Button'>
            <Setter Property='Height' Value='46'/>
            <Setter Property='Foreground' Value='#FCA5A5'/>
            <Setter Property='FontSize' Value='13'/>
            <Setter Property='FontWeight' Value='SemiBold'/>
            <Setter Property='Cursor' Value='Hand'/>
            <Setter Property='Template'>
                <Setter.Value>
                    <ControlTemplate TargetType='Button'>
                        <Border x:Name='bd' Background='#2A1219' BorderBrush='#7F1D1D' BorderThickness='1' CornerRadius='10'>
                            <ContentPresenter HorizontalAlignment='Center' VerticalAlignment='Center' Margin='16,0'/>
                        </Border>
                        <ControlTemplate.Triggers>
                            <Trigger Property='IsMouseOver' Value='True'>
                                <Setter TargetName='bd' Property='Background' Value='#991B1B'/>
                                <Setter TargetName='bd' Property='BorderBrush' Value='#EF4444'/>
                                <Setter Property='Foreground' Value='#FFFFFF'/>
                            </Trigger>
                            <Trigger Property='IsEnabled' Value='False'>
                                <Setter TargetName='bd' Property='Background' Value='#111827'/>
                                <Setter TargetName='bd' Property='BorderBrush' Value='#1F2937'/>
                                <Setter Property='Foreground' Value='#475569'/>
                                <Setter Property='Cursor' Value='Arrow'/>
                            </Trigger>
                        </ControlTemplate.Triggers>
                    </ControlTemplate>
                </Setter.Value>
            </Setter>
        </Style>

        <Style x:Key='ChipBtn' TargetType='Button'>
            <Setter Property='Foreground' Value='#CBD5E1'/>
            <Setter Property='FontSize' Value='12'/>
            <Setter Property='FontWeight' Value='Medium'/>
            <Setter Property='Cursor' Value='Hand'/>
            <Setter Property='Template'>
                <Setter.Value>
                    <ControlTemplate TargetType='Button'>
                        <Border x:Name='bd' Background='#1A2436' BorderBrush='#2C3B54' BorderThickness='1' CornerRadius='7' Padding='12,6'>
                            <ContentPresenter HorizontalAlignment='Center' VerticalAlignment='Center'/>
                        </Border>
                        <ControlTemplate.Triggers>
                            <Trigger Property='IsMouseOver' Value='True'>
                                <Setter TargetName='bd' Property='Background' Value='#25334C'/>
                                <Setter TargetName='bd' Property='BorderBrush' Value='#38BDF8'/>
                                <Setter Property='Foreground' Value='#F8FAFC'/>
                            </Trigger>
                            <Trigger Property='IsEnabled' Value='False'>
                                <Setter TargetName='bd' Property='Opacity' Value='0.45'/>
                                <Setter Property='Cursor' Value='Arrow'/>
                            </Trigger>
                        </ControlTemplate.Triggers>
                    </ControlTemplate>
                </Setter.Value>
            </Setter>
        </Style>

        <Style x:Key='BrowseBtn' TargetType='Button'>
            <Setter Property='Foreground' Value='#F8FAFC'/>
            <Setter Property='FontSize' Value='12.5'/>
            <Setter Property='FontWeight' Value='SemiBold'/>
            <Setter Property='Cursor' Value='Hand'/>
            <Setter Property='Template'>
                <Setter.Value>
                    <ControlTemplate TargetType='Button'>
                        <Border x:Name='bd' Background='#22304A' BorderBrush='#384B6E' BorderThickness='1' CornerRadius='8' Padding='16,0'>
                            <ContentPresenter HorizontalAlignment='Center' VerticalAlignment='Center'/>
                        </Border>
                        <ControlTemplate.Triggers>
                            <Trigger Property='IsMouseOver' Value='True'>
                                <Setter TargetName='bd' Property='Background' Value='#2C3E5F'/>
                                <Setter TargetName='bd' Property='BorderBrush' Value='#22C55E'/>
                            </Trigger>
                        </ControlTemplate.Triggers>
                    </ControlTemplate>
                </Setter.Value>
            </Setter>
        </Style>
    </Window.Resources>

    <Border Margin='18' CornerRadius='16' Background='#0B0F17' BorderBrush='#223047' BorderThickness='1'>
        <Border.Effect>
            <DropShadowEffect Color='#000000' BlurRadius='24' ShadowDepth='6' Opacity='0.65'/>
        </Border.Effect>

        <Grid>
            <Grid.RowDefinitions>
                <RowDefinition Height='Auto'/>
                <RowDefinition Height='Auto'/>
                <RowDefinition Height='Auto'/>
                <RowDefinition Height='Auto'/>
            </Grid.RowDefinitions>

            <Border x:Name='TitleBar' Grid.Row='0' Background='#0F1521' CornerRadius='15,15,0,0' Padding='18,10,12,10'>
                <Grid>
                    <StackPanel Orientation='Horizontal' VerticalAlignment='Center'>
                        <Ellipse Width='8' Height='8' Fill='#22C55E' Margin='0,0,9,0'>
                            <Ellipse.Effect>
                                <DropShadowEffect Color='#22C55E' BlurRadius='8' ShadowDepth='0' Opacity='0.9'/>
                            </Ellipse.Effect>
                        </Ellipse>
                        <TextBlock Text='PATHOGENIC VIỆT HÓA' Foreground='#CBD5E1' FontSize='11.5' FontWeight='Bold' VerticalAlignment='Center'/>
                        <Border Background='#122B22' BorderBrush='#166534' BorderThickness='1' CornerRadius='10' Padding='8,2' Margin='10,0,0,0'>
                            <TextBlock x:Name='VersionBadgeText' Text='v1.1.0' Foreground='#4ADE80' FontSize='10.5' FontWeight='SemiBold'/>
                        </Border>
                    </StackPanel>

                    <StackPanel Orientation='Horizontal' HorizontalAlignment='Right' VerticalAlignment='Center'>
                        <Button x:Name='BtnMin' Content='─' Style='{StaticResource WinCtrlBtn}' ToolTip='Thu nhỏ'/>
                        <Button x:Name='BtnClose' Content='✕' Style='{StaticResource CloseBtn}' Margin='4,0,0,0' ToolTip='Đóng'/>
                    </StackPanel>
                </Grid>
            </Border>

            <Border x:Name='HeroBanner' Grid.Row='1' Padding='24,20,24,20'>
                <Border.Background>
                    <LinearGradientBrush StartPoint='0,0' EndPoint='1,1'>
                        <GradientStop Color='#0E1626' Offset='0'/>
                        <GradientStop Color='#0D2120' Offset='0.52'/>
                        <GradientStop Color='#1A122B' Offset='1'/>
                    </LinearGradientBrush>
                </Border.Background>
                <Grid>
                    <Grid.ColumnDefinitions>
                        <ColumnDefinition Width='Auto'/>
                        <ColumnDefinition Width='*'/>
                    </Grid.ColumnDefinitions>

                    <Border Grid.Column='0' Width='74' Height='74' CornerRadius='14' BorderThickness='1.5' Padding='1' Margin='0,0,20,0' VerticalAlignment='Center'>
                        <Border.BorderBrush>
                            <LinearGradientBrush StartPoint='0,0' EndPoint='1,1'>
                                <GradientStop Color='#4ADE80' Offset='0'/>
                                <GradientStop Color='#A855F7' Offset='1'/>
                            </LinearGradientBrush>
                        </Border.BorderBrush>
                        <Border.Effect>
                            <DropShadowEffect Color='#22C55E' BlurRadius='14' ShadowDepth='0' Opacity='0.35'/>
                        </Border.Effect>
                        <Border x:Name='ArtHolder' CornerRadius='12'/>
                    </Border>

                    <StackPanel Grid.Column='1' VerticalAlignment='Center'>
                        <Image x:Name='ImgLogo' Height='34' HorizontalAlignment='Left' Stretch='Uniform' RenderOptions.BitmapScalingMode='HighQuality' Margin='0,0,0,7'/>
                        <TextBlock Text='Bản dịch Tiếng Việt theo ngữ cảnh (1.865 chuỗi + chuẩn font tiêu đề)' Foreground='#E2E8F0' FontSize='13' FontWeight='SemiBold' TextWrapping='Wrap'/>
                        <TextBlock Text='An toàn tuyệt đối • Không sửa file gốc game • Giữ nguyên thành tựu Steam' Foreground='#94A3B8' FontSize='11.5' Margin='0,3,0,0' TextWrapping='Wrap'/>
                    </StackPanel>
                </Grid>
            </Border>

            <Rectangle Grid.Row='1' VerticalAlignment='Bottom' Height='2'>
                <Rectangle.Fill>
                    <LinearGradientBrush StartPoint='0,0' EndPoint='1,0'>
                        <GradientStop Color='#22C55E' Offset='0'/>
                        <GradientStop Color='#14B8A6' Offset='0.5'/>
                        <GradientStop Color='#C084FC' Offset='1'/>
                    </LinearGradientBrush>
                </Rectangle.Fill>
            </Rectangle>

            <StackPanel Grid.Row='2' Margin='22,20,22,16'>

                <Border Background='#111827' BorderBrush='#1F2C40' BorderThickness='1' CornerRadius='12' Padding='18,16'>
                    <StackPanel>
                        <Grid Margin='0,0,0,12'>
                            <TextBlock Text='Thư mục cài đặt game Pathogenic' Foreground='#F1F5F9' FontSize='13.5' FontWeight='Bold' VerticalAlignment='Center'/>
                            <Border x:Name='StatusPill' HorizontalAlignment='Right' CornerRadius='11' Padding='10,4' Background='#132A20' BorderBrush='#166534' BorderThickness='1'>
                                <StackPanel Orientation='Horizontal' VerticalAlignment='Center'>
                                    <Ellipse x:Name='StatusDot' Width='7' Height='7' Fill='#4ADE80' Margin='0,0,7,0' VerticalAlignment='Center'/>
                                    <TextBlock x:Name='StatusText' Text='Đang kiểm tra...' Foreground='#86EFAC' FontSize='11.5' FontWeight='SemiBold' VerticalAlignment='Center'/>
                                </StackPanel>
                            </Border>
                        </Grid>

                        <Grid Margin='0,0,0,12'>
                            <Grid.ColumnDefinitions>
                                <ColumnDefinition Width='*'/>
                                <ColumnDefinition Width='10'/>
                                <ColumnDefinition Width='Auto'/>
                            </Grid.ColumnDefinitions>

                            <Border Grid.Column='0' Background='#090D16' BorderBrush='#28374E' BorderThickness='1' CornerRadius='8' Height='40' Padding='12,0'>
                                <TextBox x:Name='TxtPath'
                                         Background='Transparent'
                                         Foreground='#F8FAFC'
                                         CaretBrush='#4ADE80'
                                         BorderThickness='0'
                                         VerticalContentAlignment='Center'
                                         FontSize='13'/>
                            </Border>

                            <Button x:Name='BtnBrowse' Grid.Column='2' Content='Chọn thư mục...' Height='40' Style='{StaticResource BrowseBtn}'/>
                        </Grid>

                        <Grid>
                            <Grid.ColumnDefinitions>
                                <ColumnDefinition Width='*'/>
                                <ColumnDefinition Width='Auto'/>
                            </Grid.ColumnDefinitions>
                            <TextBlock Grid.Column='0' Text='Mẹo: Có thể kéo-thả thư mục game vào cửa sổ này' Foreground='#64748B' FontSize='11.5' VerticalAlignment='Center' TextWrapping='Wrap' Margin='0,0,12,0'/>
                            <StackPanel Grid.Column='1' Orientation='Horizontal' HorizontalAlignment='Right'>
                                <Button x:Name='BtnAutoDetect' Content='Tự động tìm Steam' Style='{StaticResource ChipBtn}'/>
                                <Button x:Name='BtnOpenMods' Content='Mở thư mục mods' Style='{StaticResource ChipBtn}' Margin='8,0,0,0'/>
                            </StackPanel>
                        </Grid>
                    </StackPanel>
                </Border>

                <Grid Margin='0,14,0,0'>
                    <Grid.ColumnDefinitions>
                        <ColumnDefinition Width='*'/>
                        <ColumnDefinition Width='10'/>
                        <ColumnDefinition Width='Auto'/>
                        <ColumnDefinition Width='10'/>
                        <ColumnDefinition Width='Auto'/>
                    </Grid.ColumnDefinitions>

                    <Button x:Name='BtnInstall' Grid.Column='0' Content='CÀI ĐẶT VIỆT HÓA' Style='{StaticResource PrimaryBtn}'/>
                    <Button x:Name='BtnLaunch' Grid.Column='2' Content='Mở game' Style='{StaticResource SecondaryBtn}'/>
                    <Button x:Name='BtnUninstall' Grid.Column='4' Content='Gỡ Việt Hóa' Style='{StaticResource DangerOutlineBtn}'/>
                </Grid>

                <Border x:Name='ToastBanner' Visibility='Collapsed' Margin='0,12,0,0' CornerRadius='9' Padding='14,10' BorderThickness='1'>
                    <TextBlock x:Name='ToastText' FontSize='12.5' FontWeight='Medium' TextWrapping='Wrap'/>
                </Border>

                <Border Background='#111827' BorderBrush='#1F2C40' BorderThickness='1' CornerRadius='12' Padding='18,14' Margin='0,14,0,0'>
                    <StackPanel>
                        <TextBlock Text='HƯỚNG DẪN CÀI ĐẶT NHANH' Foreground='#4ADE80' FontSize='11.5' FontWeight='Bold' Margin='0,0,0,11'/>

                        <Grid Margin='0,0,0,8'>
                            <Grid.ColumnDefinitions>
                                <ColumnDefinition Width='28'/>
                                <ColumnDefinition Width='*'/>
                            </Grid.ColumnDefinitions>
                            <Border Grid.Column='0' Width='20' Height='20' CornerRadius='10' Background='#132A20' BorderBrush='#166534' BorderThickness='1' VerticalAlignment='Top' HorizontalAlignment='Left'>
                                <TextBlock Text='1' Foreground='#4ADE80' FontSize='11' FontWeight='Bold' HorizontalAlignment='Center' VerticalAlignment='Center'/>
                            </Border>
                            <TextBlock Grid.Column='1' Foreground='#CBD5E1' FontSize='12.5' TextWrapping='Wrap' VerticalAlignment='Center'>
                                <Run Text='Đóng game '/><Run Text='Pathogenic' Foreground='#F8FAFC' FontWeight='SemiBold'/><Run Text=' (nếu đang mở) rồi kiểm tra thư mục game ở khung phía trên.'/>
                            </TextBlock>
                        </Grid>

                        <Grid Margin='0,0,0,8'>
                            <Grid.ColumnDefinitions>
                                <ColumnDefinition Width='28'/>
                                <ColumnDefinition Width='*'/>
                            </Grid.ColumnDefinitions>
                            <Border Grid.Column='0' Width='20' Height='20' CornerRadius='10' Background='#132A20' BorderBrush='#166534' BorderThickness='1' VerticalAlignment='Top' HorizontalAlignment='Left'>
                                <TextBlock Text='2' Foreground='#4ADE80' FontSize='11' FontWeight='Bold' HorizontalAlignment='Center' VerticalAlignment='Center'/>
                            </Border>
                            <TextBlock Grid.Column='1' Foreground='#CBD5E1' FontSize='12.5' TextWrapping='Wrap' VerticalAlignment='Center'>
                                <Run Text='Nhấn '/><Run Text='Cài đặt Việt Hóa' Foreground='#4ADE80' FontWeight='SemiBold'/><Run Text=' — công cụ tự động chép mod vào thư mục '/><Run Text='mods\bryan-vietnamese.zip' Foreground='#E2E8F0' FontFamily='Consolas' FontSize='12'/><Run Text='.'/>
                            </TextBlock>
                        </Grid>

                        <Grid Margin='0,0,0,8'>
                            <Grid.ColumnDefinitions>
                                <ColumnDefinition Width='28'/>
                                <ColumnDefinition Width='*'/>
                            </Grid.ColumnDefinitions>
                            <Border Grid.Column='0' Width='20' Height='20' CornerRadius='10' Background='#132A20' BorderBrush='#166534' BorderThickness='1' VerticalAlignment='Top' HorizontalAlignment='Left'>
                                <TextBlock Text='3' Foreground='#4ADE80' FontSize='11' FontWeight='Bold' HorizontalAlignment='Center' VerticalAlignment='Center'/>
                            </Border>
                            <TextBlock Grid.Column='1' Foreground='#CBD5E1' FontSize='12.5' TextWrapping='Wrap' VerticalAlignment='Center'>
                                <Run Text='Mở game → vào '/><Run Text='Settings → Game → Language' Foreground='#F8FAFC' FontWeight='SemiBold'/><Run Text=' → chọn '/><Run Text='Ngôn ngữ: Tiếng Việt' Foreground='#4ADE80' FontWeight='SemiBold'/><Run Text=' ở cuối danh sách.'/>
                            </TextBlock>
                        </Grid>

                        <Grid>
                            <Grid.ColumnDefinitions>
                                <ColumnDefinition Width='28'/>
                                <ColumnDefinition Width='*'/>
                            </Grid.ColumnDefinitions>
                            <Border Grid.Column='0' Width='20' Height='20' CornerRadius='10' Background='#172554' BorderBrush='#1D4ED8' BorderThickness='1' VerticalAlignment='Top' HorizontalAlignment='Left'>
                                <TextBlock Text='i' Foreground='#60A5FA' FontSize='11' FontWeight='Bold' HorizontalAlignment='Center' VerticalAlignment='Center'/>
                            </Border>
                            <TextBlock Grid.Column='1' Foreground='#94A3B8' FontSize='12' TextWrapping='Wrap' VerticalAlignment='Center'>
                                <Run Text='An toàn tuyệt đối: Không đụng file gốc '/><Run Text='pathogenic.pck' Foreground='#CBD5E1'/><Run Text=', vẫn giữ nguyên sau khi game cập nhật và có thể gỡ bất cứ lúc nào.'/>
                            </TextBlock>
                        </Grid>
                    </StackPanel>
                </Border>
            </StackPanel>

            <Border Grid.Row='3' Background='#090D16' CornerRadius='0,0,15,15' Padding='22,10'>
                <Grid>
                    <TextBlock Text='Copyright © Trần Thanh Duy' Foreground='#64748B' FontSize='11.5' VerticalAlignment='Center'/>
                    <TextBlock x:Name='FooterRightText' Text='Pathogenic Việt Hóa • v1.1.0' Foreground='#475569' FontSize='11.5' HorizontalAlignment='Right' VerticalAlignment='Center'/>
                </Grid>
            </Border>
        </Grid>
    </Border>
</Window>";

        public LauncherController()
        {
            _config = VersionHelper.LoadBundledConfig();
            Window = (Window)XamlReader.Parse(WindowXaml);
            Window.Title = "Pathogenic — Bộ Cài Việt Hóa (v" + _config.Version + ")";
            LoadEmbeddedVisuals();
            WireControls();
            _versionBadgeText.Text = "v" + _config.Version;
            _footerRightText.Text = "Pathogenic Việt Hóa • v" + _config.Version;
            RunAutoDetect(silent: true);
            StartRemoteVersionCheck();
        }

        private void LoadEmbeddedVisuals()
        {
            var imgLogo = (Image)Window.FindName("ImgLogo");
            var artHolder = (Border)Window.FindName("ArtHolder");
            if (imgLogo != null)
                imgLogo.Source = LoadEmbeddedImage(Program.ResourceLogo);
            var cardBmp = LoadEmbeddedImage(Program.ResourceCardIcon);
            if (cardBmp != null)
            {
                Window.Icon = cardBmp;
                if (artHolder != null)
                {
                    var brush = new ImageBrush(cardBmp) { Stretch = Stretch.UniformToFill };
                    RenderOptions.SetBitmapScalingMode(brush, BitmapScalingMode.HighQuality);
                    artHolder.Background = brush;
                }
            }
        }

        private BitmapImage LoadEmbeddedImage(string resName)
        {
            try
            {
                using (Stream s = Assembly.GetExecutingAssembly().GetManifestResourceStream(resName))
                {
                    if (s == null) return null;
                    var bmp = new BitmapImage();
                    bmp.BeginInit();
                    bmp.CacheOption = BitmapCacheOption.OnLoad;
                    bmp.StreamSource = s;
                    bmp.EndInit();
                    bmp.Freeze();
                    return bmp;
                }
            }
            catch
            {
                return null;
            }
        }

        private void WireControls()
        {
            _txtPath = (TextBox)Window.FindName("TxtPath");
            _versionBadgeText = (TextBlock)Window.FindName("VersionBadgeText");
            _footerRightText = (TextBlock)Window.FindName("FooterRightText");
            _statusPill = (Border)Window.FindName("StatusPill");
            _statusDot = (System.Windows.Shapes.Ellipse)Window.FindName("StatusDot");
            _statusText = (TextBlock)Window.FindName("StatusText");
            _btnInstall = (Button)Window.FindName("BtnInstall");
            _btnUninstall = (Button)Window.FindName("BtnUninstall");
            _btnLaunch = (Button)Window.FindName("BtnLaunch");
            _btnOpenMods = (Button)Window.FindName("BtnOpenMods");
            _toastBanner = (Border)Window.FindName("ToastBanner");
            _toastText = (TextBlock)Window.FindName("ToastText");

            var titleBar = (Border)Window.FindName("TitleBar");
            var heroBanner = (Border)Window.FindName("HeroBanner");
            MouseButtonEventHandler dragHandler = (s, e) =>
            {
                if (e.ChangedButton == MouseButton.Left)
                    try { Window.DragMove(); } catch { }
            };
            titleBar.MouseLeftButtonDown += dragHandler;
            heroBanner.MouseLeftButtonDown += dragHandler;

            ((Button)Window.FindName("BtnMin")).Click += (s, e) => Window.WindowState = WindowState.Minimized;
            ((Button)Window.FindName("BtnClose")).Click += (s, e) => Window.Close();

            ((Button)Window.FindName("BtnBrowse")).Click += BtnBrowse_Click;
            ((Button)Window.FindName("BtnAutoDetect")).Click += (s, e) => RunAutoDetect(silent: false);
            _btnOpenMods.Click += BtnOpenMods_Click;
            _btnInstall.Click += BtnInstall_Click;
            _btnUninstall.Click += BtnUninstall_Click;
            _btnLaunch.Click += BtnLaunch_Click;

            _txtPath.TextChanged += (s, e) => UpdatePathStatus();

            Window.DragOver += (s, e) =>
            {
                e.Effects = e.Data.GetDataPresent(DataFormats.FileDrop) ? DragDropEffects.Copy : DragDropEffects.None;
                e.Handled = true;
            };
            Window.Drop += (s, e) =>
            {
                var files = e.Data.GetData(DataFormats.FileDrop) as string[];
                if (files != null && files.Length > 0)
                {
                    _txtPath.Text = GameLocator.NormalizeGameDir(files[0]);
                    UpdatePathStatus();
                }
            };
        }

        private void StartRemoteVersionCheck()
        {
            if (string.IsNullOrWhiteSpace(_config.VersionCheckUrl)) return;
            _checkingRemote = true;
            UpdatePathStatus();
            Task.Run(() =>
            {
                var info = VersionHelper.FetchRemoteVersion(_config.VersionCheckUrl);
                Window.Dispatcher.Invoke(() =>
                {
                    _checkingRemote = false;
                    if (info != null)
                    {
                        bool remoteNewer = VersionHelper.Compare(_config.Version, info.LatestVersion) < 0;
                        bool mandatory = info.ForceUpdate || VersionHelper.Compare(_config.Version, info.MinRequiredVersion) < 0;
                        if (remoteNewer && mandatory)
                        {
                            _remoteUpdate = info;
                            _forceRemoteUpdate = true;
                        }
                    }
                    UpdatePathStatus();
                });
            });
        }

        private void RunAutoDetect(bool silent)
        {
            string detected = GameLocator.AutoDetect();
            if (!string.IsNullOrEmpty(detected))
            {
                _txtPath.Text = detected;
                UpdatePathStatus();
                if (!silent)
                    ShowToast("Đã tự động tìm thấy thư mục Pathogenic trên Steam!", ToastKind.Success);
            }
            else
            {
                UpdatePathStatus();
                if (!silent)
                    ShowToast("Không tự tìm thấy game. Hãy nhấn \"Chọn thư mục...\" hoặc kéo-thả thư mục game vào cửa sổ này.", ToastKind.Error);
            }
        }

        private void UpdatePathStatus()
        {
            if (_busy) return;
            string normalized = GameLocator.NormalizeGameDir(_txtPath.Text);
            bool valid = GameLocator.IsValidGameDir(normalized);
            bool installed = valid && GameLocator.IsModInstalled(normalized);
            string installedVer = installed ? VersionHelper.ReadInstalledModVersion(normalized) : "";

            string targetVer = (_forceRemoteUpdate && _remoteUpdate != null) ? _remoteUpdate.LatestVersion : _config.Version;

            _btnUninstall.IsEnabled = installed && !_checkingRemote;
            _btnOpenMods.IsEnabled = valid;

            if (_checkingRemote)
            {
                _btnInstall.IsEnabled = false;
                _btnLaunch.IsEnabled = false;
                _btnInstall.Content = "ĐANG KIỂM TRA PHIÊN BẢN MỚI...";
                SetStatusPill("Đang kiểm tra cập nhật...", "#38BDF8", "#0E2433", "#075985", "#7DD3FC");
                return;
            }

            if (_forceRemoteUpdate && _remoteUpdate != null)
            {
                bool alreadyLatest = installed && VersionHelper.Compare(installedVer, targetVer) >= 0;
                bool canAutoDownload = !string.IsNullOrWhiteSpace(_remoteUpdate.ModZipUrl);
                _btnLaunch.IsEnabled = valid && alreadyLatest;

                if (alreadyLatest)
                {
                    SetStatusPill("Đã cài bản mới nhất (v" + installedVer + ")", "#4ADE80", "#0F291E", "#166534", "#86EFAC");
                    _btnInstall.IsEnabled = canAutoDownload ? valid : true;
                    _btnInstall.Content = canAutoDownload
                        ? ("CÀI LẠI BẢN MỚI NHẤT (v" + targetVer + ")")
                        : ("TẢI BỘ CÀI MỚI NHẤT (v" + targetVer + ")");
                }
                else
                {
                    if (canAutoDownload)
                    {
                        _btnInstall.IsEnabled = valid;
                        _btnInstall.Content = "BẮT BUỘC TẢI & CÀI BẢN MỚI (v" + targetVer + ")";
                    }
                    else
                    {
                        _btnInstall.IsEnabled = true;
                        _btnInstall.Content = "TẢI BỘ CÀI MỚI NHẤT (v" + targetVer + ")";
                    }
                    string pillText = installed
                        ? ("Bản cũ v" + installedVer + " → Bắt buộc lên v" + targetVer)
                        : ("Bắt buộc cài bản mới v" + targetVer);
                    SetStatusPill(pillText, "#FB923C", "#2E1A0B", "#C2410C", "#FDBA74");
                    string note = string.IsNullOrWhiteSpace(_remoteUpdate.Changelog) ? "" : (" " + _remoteUpdate.Changelog);
                    ShowToast("⚠ Đã có bản Việt Hóa mới v" + targetVer + " (bộ cài này là bản cũ v" + _config.Version + ") — Bắt buộc cập nhật trước khi chơi!" + note, ToastKind.Warn);
                }
                return;
            }

            bool needsLocalUpdate = installed && VersionHelper.Compare(installedVer, targetVer) < 0;
            _btnLaunch.IsEnabled = valid && !needsLocalUpdate;
            _btnInstall.IsEnabled = valid;

            if (string.IsNullOrWhiteSpace(_txtPath.Text))
            {
                SetStatusPill("Chưa chọn thư mục", "#FACC15", "#27220D", "#854D0E", "#FEF08A");
                _btnInstall.Content = "CÀI ĐẶT VIỆT HÓA (v" + targetVer + ")";
            }
            else if (!valid)
            {
                SetStatusPill("Không tìm thấy pathogenic.exe", "#F87171", "#2B1117", "#991B1B", "#FCA5A5");
                _btnInstall.Content = "CÀI ĐẶT VIỆT HÓA (v" + targetVer + ")";
            }
            else if (needsLocalUpdate)
            {
                SetStatusPill("Bản cũ v" + installedVer + " → Bắt buộc lên v" + targetVer, "#FB923C", "#2E1A0B", "#C2410C", "#FDBA74");
                _btnInstall.Content = "BẮT BUỘC CẬP NHẬT LÊN v" + targetVer;
                ShowToast("⚠ Máy bạn đang dùng bản Việt Hóa cũ (v" + installedVer + "). Bắt buộc cập nhật lên v" + targetVer + " trước khi mở game!", ToastKind.Warn);
            }
            else if (installed)
            {
                SetStatusPill("Đã cài Việt Hóa (v" + installedVer + ")", "#4ADE80", "#0F291E", "#166534", "#86EFAC");
                _btnInstall.Content = "CÀI LẠI VIỆT HÓA (v" + targetVer + ")";
            }
            else
            {
                SetStatusPill("Sẵn sàng cài đặt (v" + targetVer + ")", "#38BDF8", "#0E2433", "#075985", "#7DD3FC");
                _btnInstall.Content = "CÀI ĐẶT VIỆT HÓA (v" + targetVer + ")";
            }
        }

        private void SetStatusPill(string text, string dotHex, string bgHex, string borderHex, string fgHex)
        {
            _statusText.Text = text;
            _statusDot.Fill = BrushFromHex(dotHex);
            _statusPill.Background = BrushFromHex(bgHex);
            _statusPill.BorderBrush = BrushFromHex(borderHex);
            _statusText.Foreground = BrushFromHex(fgHex);
        }

        private enum ToastKind { Success, Warn, Error }

        private void ShowToast(string message, ToastKind kind)
        {
            _toastText.Text = message;
            if (kind == ToastKind.Success)
            {
                _toastBanner.Background = BrushFromHex("#0F291E");
                _toastBanner.BorderBrush = BrushFromHex("#166534");
                _toastText.Foreground = BrushFromHex("#86EFAC");
            }
            else if (kind == ToastKind.Warn)
            {
                _toastBanner.Background = BrushFromHex("#2E1A0B");
                _toastBanner.BorderBrush = BrushFromHex("#C2410C");
                _toastText.Foreground = BrushFromHex("#FDBA74");
            }
            else
            {
                _toastBanner.Background = BrushFromHex("#2B1117");
                _toastBanner.BorderBrush = BrushFromHex("#991B1B");
                _toastText.Foreground = BrushFromHex("#FCA5A5");
            }
            _toastBanner.Visibility = Visibility.Visible;
        }

        private void HideToast()
        {
            _toastBanner.Visibility = Visibility.Collapsed;
        }

        private static SolidColorBrush BrushFromHex(string hex)
        {
            return (SolidColorBrush)(new BrushConverter().ConvertFrom(hex));
        }

        private void BtnBrowse_Click(object sender, RoutedEventArgs e)
        {
            var dlg = new OpenFileDialog
            {
                Title = "Chọn file pathogenic.exe hoặc mở thư mục Pathogenic rồi nhấn Open",
                Filter = "Pathogenic (pathogenic.exe)|pathogenic.exe|Tất cả (*.*)|*.*",
                ValidateNames = false,
                CheckFileExists = false,
                CheckPathExists = true,
                FileName = "pathogenic.exe"
            };
            if (Directory.Exists(_txtPath.Text))
                dlg.InitialDirectory = _txtPath.Text;

            if (dlg.ShowDialog(Window) == true)
            {
                string picked = dlg.FileName;
                string dir = Directory.Exists(picked) ? picked : Path.GetDirectoryName(picked);
                _txtPath.Text = GameLocator.NormalizeGameDir(dir);
                HideToast();
                UpdatePathStatus();
            }
        }

        private void BtnOpenMods_Click(object sender, RoutedEventArgs e)
        {
            string dir = GameLocator.NormalizeGameDir(_txtPath.Text);
            if (!GameLocator.IsValidGameDir(dir)) return;
            string modsDir = Path.Combine(dir, "mods");
            if (!Directory.Exists(modsDir))
                Directory.CreateDirectory(modsDir);
            try { Process.Start("explorer.exe", modsDir); } catch { }
        }

        private void BtnInstall_Click(object sender, RoutedEventArgs e)
        {
            if (_busy) return;

            // Mandatory online update flow when this installer binary is outdated
            if (_forceRemoteUpdate && _remoteUpdate != null)
            {
                if (string.IsNullOrWhiteSpace(_remoteUpdate.ModZipUrl))
                {
                    string dl = !string.IsNullOrWhiteSpace(_remoteUpdate.WindowsDownloadUrl)
                        ? _remoteUpdate.WindowsDownloadUrl
                        : _remoteUpdate.ReleasePageUrl;
                    if (!string.IsNullOrWhiteSpace(dl))
                    {
                        try { Process.Start(new ProcessStartInfo(dl) { UseShellExecute = true }); } catch { }
                    }
                    else
                    {
                        ShowToast("Vui lòng tải bộ cài phiên bản mới v" + _remoteUpdate.LatestVersion + " để tiếp tục.", ToastKind.Warn);
                    }
                    return;
                }

                DownloadAndInstallRemote(_remoteUpdate);
                return;
            }

            if (ModInstaller.IsGameRunning())
            {
                var res = MessageBox.Show(
                    Window,
                    "Game Pathogenic đang chạy!\nBạn nên đóng game trước khi cài để tránh lỗi khóa file.\n\nVẫn tiếp tục cài đặt?",
                    "Cảnh báo",
                    MessageBoxButton.YesNo,
                    MessageBoxImage.Warning
                );
                if (res != MessageBoxResult.Yes) return;
            }

            string targetDir = GameLocator.NormalizeGameDir(_txtPath.Text);
            _txtPath.Text = targetDir;

            string err;
            if (ModInstaller.Install(targetDir, true, null, out err))
            {
                UpdatePathStatus();
                ShowToast("✓ Cài đặt Việt Hóa v" + _config.Version + " thành công! Hãy mở game → Settings → Game → Language → chọn \"Ngôn ngữ: Tiếng Việt\".", ToastKind.Success);
            }
            else
            {
                ShowToast("✗ Cài đặt thất bại: " + err, ToastKind.Error);
            }
        }

        private void DownloadAndInstallRemote(RemoteVersionInfo info)
        {
            if (ModInstaller.IsGameRunning())
            {
                MessageBox.Show(Window, "Vui lòng đóng game Pathogenic trước khi cập nhật bản Việt Hóa.", "Thông báo", MessageBoxButton.OK, MessageBoxImage.Warning);
                return;
            }
            string targetDir = GameLocator.NormalizeGameDir(_txtPath.Text);
            if (!GameLocator.IsValidGameDir(targetDir))
            {
                ShowToast("✗ Vui lòng chọn đúng thư mục game Pathogenic trước.", ToastKind.Error);
                return;
            }

            _busy = true;
            _btnInstall.IsEnabled = false;
            _btnInstall.Content = "ĐANG TẢI BẢN MỚI v" + info.LatestVersion + "...";
            ShowToast("Đang tải bản Việt Hóa mới nhất v" + info.LatestVersion + "...", ToastKind.Warn);

            Task.Run(() =>
            {
                byte[] downloaded = null;
                string dlErr = null;
                try
                {
                    ServicePointManager.SecurityProtocol = (SecurityProtocolType)3072 | SecurityProtocolType.Tls12;
                    using (var wc = new WebClient())
                    {
                        wc.Headers.Add("User-Agent", "PathogenicVietHoaInstaller/1.2.0");
                        wc.Headers.Add("Cache-Control", "no-cache");
                        downloaded = wc.DownloadData(VersionHelper.AppendCacheBuster(info.ModZipUrl));
                    }
                    if (!string.IsNullOrWhiteSpace(info.ModZipSha256))
                    {
                        string got = VersionHelper.ComputeSha256Hex(downloaded);
                        if (!string.Equals(got, info.ModZipSha256.Trim(), StringComparison.OrdinalIgnoreCase))
                        {
                            dlErr = "Tệp tải xuống không khớp mã kiểm tra SHA-256.";
                            downloaded = null;
                        }
                    }
                }
                catch (Exception ex)
                {
                    dlErr = ex.Message;
                }

                Window.Dispatcher.Invoke(() =>
                {
                    _busy = false;
                    if (downloaded == null)
                    {
                        UpdatePathStatus();
                        ShowToast("✗ Không thể tải bản mới: " + dlErr, ToastKind.Error);
                        return;
                    }
                    string insErr;
                    if (ModInstaller.Install(targetDir, true, downloaded, out insErr))
                    {
                        UpdatePathStatus();
                        ShowToast("✓ Đã tải và cài đặt thành công bản Việt Hóa mới nhất v" + info.LatestVersion + "!", ToastKind.Success);
                    }
                    else
                    {
                        UpdatePathStatus();
                        ShowToast("✗ Cài đặt thất bại: " + insErr, ToastKind.Error);
                    }
                });
            });
        }

        private void BtnUninstall_Click(object sender, RoutedEventArgs e)
        {
            if (ModInstaller.IsGameRunning())
            {
                ShowToast("Vui lòng đóng game Pathogenic trước khi gỡ bản Việt Hóa.", ToastKind.Error);
                return;
            }

            string targetDir = GameLocator.NormalizeGameDir(_txtPath.Text);
            var confirm = MessageBox.Show(
                Window,
                "Bạn có chắc muốn gỡ bản Việt Hóa khỏi thư mục game?\n(File gốc pathogenic.pck không bị ảnh hưởng)",
                "Xác nhận gỡ Việt Hóa",
                MessageBoxButton.YesNo,
                MessageBoxImage.Question
            );
            if (confirm != MessageBoxResult.Yes) return;

            string err;
            if (ModInstaller.Uninstall(targetDir, out err))
            {
                HideToast();
                UpdatePathStatus();
                ShowToast("Đã gỡ bỏ bản Việt Hóa thành công. Game đã trở về nguyên bản.", ToastKind.Success);
            }
            else
            {
                ShowToast("✗ Không thể gỡ cài đặt: " + err, ToastKind.Error);
            }
        }

        private void BtnLaunch_Click(object sender, RoutedEventArgs e)
        {
            string targetDir = GameLocator.NormalizeGameDir(_txtPath.Text);
            try
            {
                if (targetDir.IndexOf("steamapps", StringComparison.OrdinalIgnoreCase) >= 0)
                {
                    Process.Start(new ProcessStartInfo("steam://rungameid/" + Program.SteamAppId) { UseShellExecute = true });
                }
                else
                {
                    string exe = Path.Combine(targetDir, "pathogenic.exe");
                    if (File.Exists(exe))
                        Process.Start(new ProcessStartInfo(exe) { WorkingDirectory = targetDir, UseShellExecute = true });
                }
            }
            catch (Exception ex)
            {
                ShowToast("Không thể mở game tự động: " + ex.Message, ToastKind.Error);
            }
        }
    }
}
