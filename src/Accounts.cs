using System;
using System.IO;
using System.Net;
using System.Text;
using System.Linq;
using System.Drawing;
using System.Drawing.Drawing2D;
using System.Drawing.Text;
using System.Diagnostics;
using System.Management;
using System.Threading;
using System.Threading.Tasks;
using System.Globalization;
using System.Windows.Forms;
using System.Collections.Generic;
using System.Runtime.InteropServices;
using System.Security.Cryptography;
using System.Web.Script.Serialization;
using Microsoft.Win32;

class AccountPanel : Form {
    static readonly string homeA = Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.UserProfile),".codex");
    static readonly string vault = Path.Combine(homeA,"account-switch.dpapi");
    static readonly string auth = Path.Combine(homeA,"auth.json");
    static readonly string settingsFile = Path.Combine(homeA,"account-switch.settings.json");
    static readonly string legacyLangFile = Path.Combine(homeA,"account-switch.lang");
    static readonly string install = @"\OpenAI.Codex_";
    static readonly object vaultLock = new object();
    const string OAuthRefreshUrl = "https://auth.openai.com/oauth/token";
    const string OAuthClientId = "app_EMoamEEZ73f0CkXaXp7hrann";
    const string ShowEventName = @"Local\CodexAccountPanelShowEvent";

    // ==================== Settings & Localization ====================
    class AppSettings {
        public string Language;       // "zh" | "en"
        public string Theme;          // "system" | "light" | "dark"
        public bool AlwaysOnTop;
        public bool MinimizeToTray;
        public Dictionary<string,string> Aliases;
    }
    static AppSettings settings = LoadSettings();
    static bool isEnglish {
        get { return string.Equals(settings.Language,"en",StringComparison.OrdinalIgnoreCase); }
    }
    static string T(string zh,string en){ return isEnglish ? en : zh; }

    static AppSettings LoadSettings(){
        var def = new AppSettings{
            Language = CultureInfo.CurrentUICulture.TwoLetterISOLanguageName.Equals("zh",StringComparison.OrdinalIgnoreCase) ? "zh" : "en",
            Theme = "system",
            AlwaysOnTop = false,
            MinimizeToTray = true,
            Aliases = new Dictionary<string,string>(StringComparer.Ordinal)
        };
        try{
            if(File.Exists(settingsFile)){
                var d = new JavaScriptSerializer().Deserialize<Dictionary<string,object>>(File.ReadAllText(settingsFile,Encoding.UTF8));
                if(d!=null){
                    string lang = GetString(d,"language");
                    if(lang=="zh"||lang=="en") def.Language = lang;
                    string th = GetString(d,"theme");
                    if(th=="system"||th=="light"||th=="dark") def.Theme = th;
                    if(d.ContainsKey("always_on_top")) def.AlwaysOnTop = GetBool(d,"always_on_top");
                    if(d.ContainsKey("minimize_to_tray")) def.MinimizeToTray = GetBool(d,"minimize_to_tray");
                    var al = GetDict(d,"aliases");
                    if(al!=null){
                        foreach(var kv in al){
                            var val = kv.Value as string;
                            if(!string.IsNullOrEmpty(val)) def.Aliases[kv.Key] = val.Trim();
                        }
                    }
                }
            }else if(File.Exists(legacyLangFile)){
                string s = File.ReadAllText(legacyLangFile).Trim().ToLowerInvariant();
                if(s=="en"||s=="zh") def.Language = s;
            }
        }catch(Exception){}
        return def;
    }
    static void SaveSettings(){
        try{
            if(!Directory.Exists(homeA)) Directory.CreateDirectory(homeA);
            var payload = new Dictionary<string,object>();
            payload["language"] = settings.Language;
            payload["theme"] = settings.Theme;
            payload["always_on_top"] = settings.AlwaysOnTop;
            payload["minimize_to_tray"] = settings.MinimizeToTray;
            payload["aliases"] = settings.Aliases ?? new Dictionary<string,string>();
            byte[] data = Encoding.UTF8.GetBytes(new JavaScriptSerializer().Serialize(payload));
            Atomic(settingsFile,data);
        }catch(Exception){}
    }
    static string GetAlias(string accountId){
        if(string.IsNullOrEmpty(accountId)||settings.Aliases==null) return "";
        string a;
        return settings.Aliases.TryGetValue(accountId,out a) ? (a ?? "") : "";
    }
    static void SetAlias(string accountId,string alias){
        if(string.IsNullOrEmpty(accountId)) return;
        if(settings.Aliases==null) settings.Aliases = new Dictionary<string,string>(StringComparer.Ordinal);
        string trimmed = (alias ?? "").Trim();
        if(trimmed.Length==0) settings.Aliases.Remove(accountId);
        else settings.Aliases[accountId] = trimmed;
        SaveSettings();
    }

    // ==================== Theme Palette ====================
    class ThemePalette {
        public bool IsDark;
        public Color FormBg, CardBg, CardHoverBg, CardPressedBg, Border, BorderHover, Divider;
        public Color TextPrimary, TextSecondary, TextMuted;
        public Color PillBg, PillHoverBg, PillFg, PillHoverFg;
        public Color TrackBg, ActiveTrackBg;
        public Color DangerBg, DangerHoverBg, DangerPressedBg, DangerBorder, DangerFg;
        public Color MenuHighlight, MenuDangerHighlight;
        public Color[] Accents, ActiveBgs, SoftBgs;
        public Color DotRun, HaloRun, DotWork, HaloWork, DotErr, HaloErr, DotIdle, HaloIdle;
        public Color BannerErrText, QuotaWarnText, QuotaLowText;

        public static readonly ThemePalette Light = new ThemePalette{
            IsDark = false,
            FormBg = Color.FromArgb(245,247,250),
            CardBg = Color.White,
            CardHoverBg = Color.FromArgb(249,250,251),
            CardPressedBg = Color.FromArgb(241,245,249),
            Border = Color.FromArgb(226,232,240),
            BorderHover = Color.FromArgb(203,213,225),
            Divider = Color.FromArgb(234,239,245),
            TextPrimary = Color.FromArgb(15,23,42),
            TextSecondary = Color.FromArgb(71,85,105),
            TextMuted = Color.FromArgb(148,163,184),
            PillBg = Color.FromArgb(241,245,249),
            PillHoverBg = Color.FromArgb(226,232,240),
            PillFg = Color.FromArgb(51,65,85),
            PillHoverFg = Color.FromArgb(15,23,42),
            TrackBg = Color.FromArgb(226,232,240),
            ActiveTrackBg = Color.FromArgb(215,229,232),
            DangerBg = Color.FromArgb(254,242,242),
            DangerHoverBg = Color.FromArgb(254,226,226),
            DangerPressedBg = Color.FromArgb(254,202,202),
            DangerBorder = Color.FromArgb(239,68,68),
            DangerFg = Color.FromArgb(185,28,28),
            MenuHighlight = Color.FromArgb(241,245,249),
            MenuDangerHighlight = Color.FromArgb(254,242,242),
            Accents = new[]{
                Color.FromArgb(15,76,92),Color.FromArgb(15,118,110),Color.FromArgb(55,48,163),
                Color.FromArgb(109,40,217),Color.FromArgb(180,83,9),Color.FromArgb(190,18,60)
            },
            ActiveBgs = new[]{
                Color.FromArgb(238,246,248),Color.FromArgb(236,253,245),Color.FromArgb(238,242,255),
                Color.FromArgb(245,243,255),Color.FromArgb(255,251,235),Color.FromArgb(255,241,242)
            },
            SoftBgs = new[]{
                Color.FromArgb(224,239,244),Color.FromArgb(209,250,229),Color.FromArgb(224,231,255),
                Color.FromArgb(237,233,254),Color.FromArgb(254,243,199),Color.FromArgb(255,228,230)
            },
            DotRun = Color.FromArgb(16,185,129), HaloRun = Color.FromArgb(209,250,229),
            DotWork = Color.FromArgb(245,158,11), HaloWork = Color.FromArgb(254,243,199),
            DotErr = Color.FromArgb(239,68,68), HaloErr = Color.FromArgb(254,226,226),
            DotIdle = Color.FromArgb(148,163,184), HaloIdle = Color.FromArgb(226,232,240),
            BannerErrText = Color.FromArgb(185,28,28),
            QuotaWarnText = Color.FromArgb(180,83,9),
            QuotaLowText = Color.FromArgb(185,28,28)
        };

        public static readonly ThemePalette Dark = new ThemePalette{
            IsDark = true,
            FormBg = Color.FromArgb(17,24,39),
            CardBg = Color.FromArgb(30,41,59),
            CardHoverBg = Color.FromArgb(38,52,73),
            CardPressedBg = Color.FromArgb(51,65,85),
            Border = Color.FromArgb(51,65,85),
            BorderHover = Color.FromArgb(71,85,105),
            Divider = Color.FromArgb(45,59,80),
            TextPrimary = Color.FromArgb(241,245,249),
            TextSecondary = Color.FromArgb(148,163,184),
            TextMuted = Color.FromArgb(100,116,139),
            PillBg = Color.FromArgb(51,65,85),
            PillHoverBg = Color.FromArgb(71,85,105),
            PillFg = Color.FromArgb(226,232,240),
            PillHoverFg = Color.White,
            TrackBg = Color.FromArgb(51,65,85),
            ActiveTrackBg = Color.FromArgb(51,65,85),
            DangerBg = Color.FromArgb(69,26,32),
            DangerHoverBg = Color.FromArgb(95,30,38),
            DangerPressedBg = Color.FromArgb(127,29,29),
            DangerBorder = Color.FromArgb(248,113,113),
            DangerFg = Color.FromArgb(252,165,165),
            MenuHighlight = Color.FromArgb(51,65,85),
            MenuDangerHighlight = Color.FromArgb(69,26,32),
            Accents = new[]{
                Color.FromArgb(34,184,207),Color.FromArgb(20,184,166),Color.FromArgb(129,140,248),
                Color.FromArgb(167,139,250),Color.FromArgb(245,158,11),Color.FromArgb(251,113,133)
            },
            ActiveBgs = new[]{
                Color.FromArgb(19,45,56),Color.FromArgb(17,48,46),Color.FromArgb(30,33,66),
                Color.FromArgb(40,29,66),Color.FromArgb(48,35,21),Color.FromArgb(53,25,35)
            },
            SoftBgs = new[]{
                Color.FromArgb(22,58,71),Color.FromArgb(19,64,60),Color.FromArgb(38,42,84),
                Color.FromArgb(52,37,84),Color.FromArgb(66,47,24),Color.FromArgb(72,31,45)
            },
            DotRun = Color.FromArgb(52,211,153), HaloRun = Color.FromArgb(20,66,52),
            DotWork = Color.FromArgb(251,191,36), HaloWork = Color.FromArgb(66,50,18),
            DotErr = Color.FromArgb(248,113,113), HaloErr = Color.FromArgb(74,28,34),
            DotIdle = Color.FromArgb(148,163,184), HaloIdle = Color.FromArgb(51,65,85),
            BannerErrText = Color.FromArgb(252,165,165),
            QuotaWarnText = Color.FromArgb(251,191,36),
            QuotaLowText = Color.FromArgb(248,113,113)
        };
    }

    static bool SystemPrefersDark(){
        try{
            using(var key = Registry.CurrentUser.OpenSubKey(@"Software\Microsoft\Windows\CurrentVersion\Themes\Personalize")){
                if(key!=null){
                    object v = key.GetValue("AppsUseLightTheme");
                    if(v is int) return ((int)v)==0;
                }
            }
        }catch(Exception){}
        return false;
    }
    static ThemePalette CurrentTheme(){
        if(settings.Theme=="dark") return ThemePalette.Dark;
        if(settings.Theme=="light") return ThemePalette.Light;
        return SystemPrefersDark() ? ThemePalette.Dark : ThemePalette.Light;
    }

    // ==================== Win32 Interop ====================
    [DllImport("user32.dll")]
    static extern bool SetProcessDPIAware();
    [DllImport("user32.dll",SetLastError=true)]
    static extern bool DestroyIcon(IntPtr hIcon);
    [DllImport("user32.dll")]
    static extern bool SetForegroundWindow(IntPtr hWnd);
    [DllImport("dwmapi.dll")]
    static extern int DwmSetWindowAttribute(IntPtr hwnd,int attr,ref int attrValue,int attrSize);

    static void ApplyTitleBarTheme(Form form,bool dark){
        if(form==null||!form.IsHandleCreated) return;
        try{
            int val = dark ? 1 : 0;
            if(DwmSetWindowAttribute(form.Handle,20,ref val,sizeof(int))!=0){
                DwmSetWindowAttribute(form.Handle,19,ref val,sizeof(int));
            }
        }catch(Exception){}
    }

    // ==================== Process & Codex Control ====================
    class Host {
        public Process Process;
        public string PathName;
        public long Started;
    }
    static List<Host> Inspect(){
        var result = new List<Host>();
        int currentSession;
        using(var self = Process.GetCurrentProcess()) currentSession = self.SessionId;
        using(var query = new ManagementObjectSearcher("SELECT ProcessId,CommandLine,ExecutablePath FROM Win32_Process WHERE Name='ChatGPT.exe'")){
            foreach(ManagementObject proc in query.Get()){
                string path = proc["ExecutablePath"] as string;
                string line = proc["CommandLine"] as string;
                if(path==null||path.IndexOf(install,StringComparison.OrdinalIgnoreCase)<0) continue;
                if(!string.Equals(Path.GetFileName(path),"ChatGPT.exe",StringComparison.OrdinalIgnoreCase)) continue;
                if(line==null) throw new Exception(T("无法确认 Codex 进程身份，请手动退出后再试。","Unable to verify Codex process identity. Please close Codex manually and retry."));
                if(line.Contains("--type=")||line.Contains("--crashpad-handler")) continue;
                if(line.Contains("--user-data-dir")) throw new Exception(T("检测到额外 Codex 配置，请先退出其他实例。","Extra Codex profile detected. Please close other Codex instances first."));
                try{
                    var p = Process.GetProcessById(Convert.ToInt32(proc["ProcessId"]));
                    if(p.SessionId!=currentSession) continue;
                    if(!string.Equals(p.MainModule.FileName,path,StringComparison.OrdinalIgnoreCase)) continue;
                    result.Add(new Host{
                        Process = p,
                        PathName = path,
                        Started = new DateTimeOffset(p.StartTime).ToUnixTimeSeconds()
                    });
                }catch(ArgumentException){}catch(InvalidOperationException){}
            }
        }
        return result;
    }
    static string FindApp(List<Host> hosts){
        if(hosts!=null&&hosts.Count>0) return hosts[0].PathName;
        var powershell = Path.Combine(Environment.SystemDirectory,@"WindowsPowerShell\v1.0\powershell.exe");
        var start = new ProcessStartInfo(powershell,"-NoProfile -NonInteractive -Command \"(Get-AppxPackage OpenAI.Codex | Select-Object -First 1).InstallLocation\""){
            CreateNoWindow = true,UseShellExecute = false,RedirectStandardOutput = true
        };
        using(var p = Process.Start(start)){
            string location = p.StandardOutput.ReadToEnd().Trim();
            if(!Path.IsPathRooted(location)) throw new Exception(T("找不到已安装的 Codex。","Installed Codex application not found."));
            return Path.Combine(location,"app","ChatGPT.exe");
        }
    }
    static ProcessStartInfo LaunchInfo(string app){
        var ps = new ProcessStartInfo(app){UseShellExecute = false,WorkingDirectory = Path.GetDirectoryName(app)};
        foreach(var key in ps.EnvironmentVariables.Keys.Cast<string>().ToArray()){
            if(key.StartsWith("CODEX_",StringComparison.OrdinalIgnoreCase)||key.StartsWith("OPENAI_",StringComparison.OrdinalIgnoreCase))
                ps.EnvironmentVariables.Remove(key);
        }
        ps.EnvironmentVariables["CODEX_HOME"] = homeA;
        return ps;
    }
    static void VerifyLogin(string app,string label){
        var spec = LaunchInfo(app);
        spec.FileName = Path.Combine(Path.GetDirectoryName(app),"resources","codex.exe");
        spec.Arguments = "login status";
        spec.CreateNoWindow = true;
        spec.RedirectStandardOutput = true;
        spec.RedirectStandardError = true;
        using(var p = Process.Start(spec)){
            p.BeginOutputReadLine();
            p.BeginErrorReadLine();
            if(!p.WaitForExit(15000)) throw new Exception(T("登录状态检查超时，请稍后重试。","Login status check timed out. Please try again."));
            if(p.ExitCode!=0) throw new Exception(T("账号 "+label+" 的登录已失效，请重新登录。","Login expired for "+label+". Please sign in again."));
        }
    }

    // ==================== SQLite In-Progress Turn Check ====================
    [DllImport("winsqlite3.dll",CallingConvention=CallingConvention.Cdecl)]
    static extern int sqlite3_open_v2(byte[] name,out IntPtr db,int flags,IntPtr vfs);
    [DllImport("winsqlite3.dll",CallingConvention=CallingConvention.Cdecl)]
    static extern int sqlite3_prepare_v2(IntPtr db,byte[] sql,int length,out IntPtr statement,IntPtr tail);
    [DllImport("winsqlite3.dll",CallingConvention=CallingConvention.Cdecl)]
    static extern int sqlite3_step(IntPtr statement);
    [DllImport("winsqlite3.dll",CallingConvention=CallingConvention.Cdecl)]
    static extern int sqlite3_finalize(IntPtr statement);
    [DllImport("winsqlite3.dll",CallingConvention=CallingConvention.Cdecl)]
    static extern int sqlite3_close(IntPtr db);

    static bool InProgress(string folder,long started){
        var file = Path.Combine(folder,"thread_history_1.sqlite");
        if(!File.Exists(file)) throw new Exception(T("无法检查任务状态，请先退出 Codex 再切换。","Cannot inspect active task state. Please close Codex before switching."));
        IntPtr db = IntPtr.Zero, statement = IntPtr.Zero;
        try{
            if(sqlite3_open_v2(Encoding.UTF8.GetBytes(file+"\0"),out db,1,IntPtr.Zero)!=0)
                throw new Exception(T("无法读取任务状态，请稍后重试。","Unable to read task state. Please try again."));
            string sql = "SELECT 1 FROM thread_turns t WHERE status='inProgress' AND started_at>="+(started-2).ToString(CultureInfo.InvariantCulture)
                +" AND NOT EXISTS(SELECT 1 FROM thread_turns n WHERE n.thread_id=t.thread_id AND n.started_at>t.started_at) LIMIT 1";
            if(sqlite3_prepare_v2(db,Encoding.UTF8.GetBytes(sql+"\0"),-1,out statement,IntPtr.Zero)!=0)
                throw new Exception(T("无法核对任务，请先退出 Codex 再切换。","Cannot verify active task. Please close Codex first."));
            int result = sqlite3_step(statement);
            if(result==100) return true;
            if(result!=101) throw new Exception(T("正在保存，请稍后重试。","Codex is saving data. Please retry shortly."));
            return false;
        }finally{
            if(statement!=IntPtr.Zero) sqlite3_finalize(statement);
            if(db!=IntPtr.Zero) sqlite3_close(db);
        }
    }

    // ==================== Windows Restart Manager ====================
    [StructLayout(LayoutKind.Sequential)]
    struct Identity {
        public int Pid;
        public uint Low,High;
        public Identity(Process process){
            Pid = process.Id;
            long start = process.StartTime.ToFileTimeUtc();
            Low = unchecked((uint)start);
            High = (uint)(start>>32);
        }
    }
    [StructLayout(LayoutKind.Sequential,CharSet=CharSet.Unicode)]
    struct Affected {
        public Identity App;
        [MarshalAs(UnmanagedType.ByValTStr,SizeConst=256)]public string Name;
        [MarshalAs(UnmanagedType.ByValTStr,SizeConst=64)]public string Service;
        public int Kind;
        public uint Status,Session;
        public int Restartable;
    }
    [DllImport("rstrtmgr.dll",CharSet=CharSet.Unicode,ExactSpelling=true)]
    static extern int RmStartSession(out uint session,uint flags,StringBuilder id);
    [DllImport("rstrtmgr.dll",ExactSpelling=true)]
    static extern int RmRegisterResources(uint session,uint files,IntPtr names,uint count,[In] Identity[] apps,uint services,IntPtr serviceNames);
    [DllImport("rstrtmgr.dll",ExactSpelling=true)]
    static extern int RmGetList(uint session,out uint needed,ref uint count,[In,Out] Affected[] apps,out uint reasons);
    [DllImport("rstrtmgr.dll",ExactSpelling=true)]
    static extern int RmShutdown(uint session,uint flags,IntPtr progress);
    [DllImport("rstrtmgr.dll",ExactSpelling=true)]
    static extern int RmEndSession(uint session);

    static void RequestExit(Process process){
        if(process.HasExited) return;
        uint handle;
        int rc = RmStartSession(out handle,0,new StringBuilder(33));
        if(rc!=0) throw new Exception(T("Windows 无法准备退出 ("+rc+")。","Windows could not prepare shutdown ("+rc+")."));
        try{
            var identity = new Identity(process);
            rc = RmRegisterResources(handle,0,IntPtr.Zero,1,new[]{identity},0,IntPtr.Zero);
            if(rc!=0) throw new Exception(T("无法定位正在运行的实例 ("+rc+")。","Unable to target running instance ("+rc+")."));
            var affected = new Affected[1];
            uint count = 1, needed, reasons;
            rc = RmGetList(handle,out needed,ref count,affected,out reasons);
            if(process.HasExited) return;
            if(rc!=0||count!=1||reasons!=0||!affected[0].App.Equals(identity)||affected[0].Session!=(uint)process.SessionId)
                throw new Exception(T("无法单独退出目标实例，已暂停切换。","Cannot safely isolate target Codex instance. Switch paused."));
            rc = RmShutdown(handle,0,IntPtr.Zero);
            if(rc!=0&&!process.HasExited) throw new Exception(T("Codex 暂未同意退出 ("+rc+")，请检查任务。","Codex declined exit ("+rc+"). Please check active tasks."));
        }finally{ RmEndSession(handle); }
    }

    static bool BusyHost(Host h){
        if(h.Process.HasExited) return false;
        return InProgress(homeA,h.Started);
    }
    static bool SameInstance(Host first,Host next){
        return first.Process.Id==next.Process.Id&&first.Started==next.Started&&
               string.Equals(first.PathName,next.PathName,StringComparison.OrdinalIgnoreCase);
    }

    // ==================== Data Models ====================
    enum StatusKind { Idle, Running, Working, Error }
    enum UsageErrorKind { None, MissingToken, NoData, TokenExpired, HttpError, NetworkError, ParseError, Custom }

    class AccountProfile {
        public string AccountId;
        public string DisplayName;
        public string Email;
        public string Name;
        public string UserId;
        public string AuthProvider;
        public long TokenExpiresAt;
        public string Initial;
        public string PlanLabel;
    }
    class UsageWindow {
        public int UsedPercent;
        public int WindowSeconds;
        public int ResetAfterSeconds;
        public long ResetAt;
        public int RemainingPercent {
            get { return Math.Max(0,Math.Min(100,100-UsedPercent)); }
        }
    }
    class AccountUsage {
        public bool Loading;
        public bool Loaded;
        public UsageErrorKind ErrorKind;
        public int HttpCode;
        public string CustomError;
        public bool LimitReached;
        public UsageWindow Primary;
        public UsageWindow Secondary;
        public string GetErrorText(){
            switch(ErrorKind){
                case UsageErrorKind.None: return "";
                case UsageErrorKind.MissingToken: return T("未找到访问令牌","Access token not found");
                case UsageErrorKind.NoData: return T("暂无额度窗口数据","No quota data available");
                case UsageErrorKind.TokenExpired: return T("令牌已过期，刷新失败，请重新登录","Token expired (refresh failed). Please re-login");
                case UsageErrorKind.HttpError: return T("额度查询失败 (HTTP "+HttpCode+")","Quota check failed (HTTP "+HttpCode+")");
                case UsageErrorKind.NetworkError: return T("额度查询失败（请检查网络/代理）","Quota check failed (check network/proxy)");
                case UsageErrorKind.ParseError: return T("额度数据解析失败","Failed to parse quota data");
                default: return CustomError ?? "";
            }
        }
    }
    class AccountSnapshot {
        public string ActiveId;
        public bool IsRunning;
        public StatusKind Kind;
        public string Message;
        public List<AccountProfile> Profiles;
    }

    // ==================== Drawing Helpers ====================
    static int Sx(float v,float scale){ return (int)Math.Round(v*scale); }
    static GraphicsPath CreateRoundedRect(RectangleF bounds,float radius){
        float d = radius*2f;
        var path = new GraphicsPath();
        if(d<=0f){ path.AddRectangle(bounds); return path; }
        if(d>bounds.Width) d = bounds.Width;
        if(d>bounds.Height) d = bounds.Height;
        path.AddArc(bounds.X,bounds.Y,d,d,180,90);
        path.AddArc(bounds.Right-d,bounds.Y,d,d,270,90);
        path.AddArc(bounds.Right-d,bounds.Bottom-d,d,d,0,90);
        path.AddArc(bounds.X,bounds.Bottom-d,d,d,90,90);
        path.CloseFigure();
        return path;
    }
    static Icon CreateAppIcon(){
        using(var bmp = new Bitmap(32,32)){
            using(var g = Graphics.FromImage(bmp)){
                g.SmoothingMode = SmoothingMode.AntiAlias;
                g.Clear(Color.Transparent);
                using(var bg = CreateRoundedRect(new RectangleF(1,1,30,30),8f))
                using(var br = new LinearGradientBrush(new Rectangle(0,0,32,32),Color.FromArgb(15,76,92),Color.FromArgb(15,118,110),45f)){
                    g.FillPath(br,bg);
                }
                using(var pen = new Pen(Color.White,2.4f){StartCap = LineCap.Round,EndCap = LineCap.Round,LineJoin = LineJoin.Round}){
                    g.DrawLine(pen,9f,12.5f,22.5f,12.5f);
                    g.DrawLines(pen,new[]{new PointF(18.5f,8.5f),new PointF(22.5f,12.5f),new PointF(18.5f,16.5f)});
                    g.DrawLine(pen,23f,19.5f,9.5f,19.5f);
                    g.DrawLines(pen,new[]{new PointF(13.5f,15.5f),new PointF(9.5f,19.5f),new PointF(13.5f,23.5f)});
                }
            }
            IntPtr hIcon = bmp.GetHicon();
            try{ return (Icon)Icon.FromHandle(hIcon).Clone(); }
            finally{ DestroyIcon(hIcon); }
        }
    }

    // ==================== Custom Controls ====================
    sealed class StatusBanner : Control {
        StatusKind kind = StatusKind.Working;
        string message = "";
        public StatusBanner(){
            SetStyle(ControlStyles.AllPaintingInWmPaint|ControlStyles.UserPaint|ControlStyles.OptimizedDoubleBuffer|ControlStyles.ResizeRedraw,true);
            TabStop = false;
        }
        public void SetState(string text,StatusKind state){
            if(message==text&&kind==state) return;
            message = text ?? "";
            kind = state;
            Invalidate();
        }
        protected override void OnPaint(PaintEventArgs e){
            var th = CurrentTheme();
            var g = e.Graphics;
            g.SmoothingMode = SmoothingMode.AntiAlias;
            g.PixelOffsetMode = PixelOffsetMode.HighQuality;
            g.TextRenderingHint = TextRenderingHint.ClearTypeGridFit;
            float s = g.DpiX/96f;
            var rect = new RectangleF(0.5f,0.5f,Width-1f,Height-1f);
            using(var path = CreateRoundedRect(rect,10f*s))
            using(var fill = new SolidBrush(th.CardBg))
            using(var border = new Pen(th.Border,1f*s)){
                g.FillPath(fill,path);
                g.DrawPath(border,path);
            }
            Color dot,halo,textColor;
            if(kind==StatusKind.Running){
                dot = th.DotRun; halo = th.HaloRun; textColor = th.TextPrimary;
            }else if(kind==StatusKind.Working){
                dot = th.DotWork; halo = th.HaloWork; textColor = th.TextPrimary;
            }else if(kind==StatusKind.Error){
                dot = th.DotErr; halo = th.HaloErr; textColor = th.BannerErrText;
            }else{
                dot = th.DotIdle; halo = th.HaloIdle; textColor = th.TextSecondary;
            }
            float haloD = 16f*s, dotD = 8f*s;
            float cx = 20f*s, cy = Height/2f;
            using(var hb = new SolidBrush(halo)) g.FillEllipse(hb,cx-haloD/2f,cy-haloD/2f,haloD,haloD);
            using(var db = new SolidBrush(dot)) g.FillEllipse(db,cx-dotD/2f,cy-dotD/2f,dotD,dotD);
            float textLeft = 38f*s, textRight = 16f*s;
            var textRect = new RectangleF(textLeft,4f*s,Math.Max(10f,Width-textLeft-textRight),Height-8f*s);
            using(var tb = new SolidBrush(textColor))
            using(var sf = new StringFormat{LineAlignment = StringAlignment.Center,Alignment = StringAlignment.Near,Trimming = StringTrimming.EllipsisCharacter}){
                g.DrawString(message,Font,tb,textRect,sf);
            }
        }
    }

    sealed class SoftButton : Control {
        public bool IsDanger;
        public bool IsToggled;
        bool hovered,pressed;
        public SoftButton(){
            SetStyle(ControlStyles.AllPaintingInWmPaint|ControlStyles.UserPaint|ControlStyles.OptimizedDoubleBuffer|ControlStyles.ResizeRedraw|ControlStyles.Selectable,true);
            Cursor = Cursors.Hand;
            TabStop = true;
        }
        protected override void OnEnabledChanged(EventArgs e){
            base.OnEnabledChanged(e);
            Cursor = Enabled ? Cursors.Hand : Cursors.Default;
            if(!Enabled){ hovered = false; pressed = false; }
            Invalidate();
        }
        protected override void OnTextChanged(EventArgs e){ base.OnTextChanged(e); Invalidate(); }
        protected override void OnMouseEnter(EventArgs e){ base.OnMouseEnter(e); if(Enabled){ hovered = true; Invalidate(); } }
        protected override void OnMouseLeave(EventArgs e){ base.OnMouseLeave(e); hovered = false; pressed = false; Invalidate(); }
        protected override void OnMouseDown(MouseEventArgs e){ base.OnMouseDown(e); if(Enabled&&e.Button==MouseButtons.Left){ pressed = true; Invalidate(); } }
        protected override void OnMouseUp(MouseEventArgs e){ base.OnMouseUp(e); if(pressed){ pressed = false; Invalidate(); } }
        protected override void OnKeyDown(KeyEventArgs e){
            base.OnKeyDown(e);
            if(Enabled&&(e.KeyCode==Keys.Space||e.KeyCode==Keys.Enter)){ e.Handled = true; OnClick(EventArgs.Empty); }
        }
        protected override void OnPaint(PaintEventArgs e){
            var th = CurrentTheme();
            var g = e.Graphics;
            g.SmoothingMode = SmoothingMode.AntiAlias;
            g.PixelOffsetMode = PixelOffsetMode.HighQuality;
            g.TextRenderingHint = TextRenderingHint.ClearTypeGridFit;
            float s = g.DpiX/96f;
            var rect = new RectangleF(0.5f,0.5f,Width-1f,Height-1f);
            Color bg,bd,fg;
            if(IsDanger&&Enabled){
                bg = pressed ? th.DangerPressedBg : (hovered ? th.DangerHoverBg : th.DangerBg);
                bd = th.DangerBorder;
                fg = th.DangerFg;
            }else if(IsToggled&&Enabled){
                bg = th.SoftBgs[0];
                bd = th.Accents[0];
                fg = th.Accents[0];
            }else{
                bg = !Enabled ? th.FormBg : (pressed ? th.CardPressedBg : (hovered ? th.CardHoverBg : th.CardBg));
                bd = !Enabled ? th.Border : (hovered ? th.BorderHover : th.Border);
                fg = !Enabled ? th.TextMuted : th.TextPrimary;
            }
            using(var path = CreateRoundedRect(rect,9f*s))
            using(var fill = new SolidBrush(bg))
            using(var pen = new Pen(bd,1f*s))
            using(var tb = new SolidBrush(fg))
            using(var sf = new StringFormat{Alignment = StringAlignment.Center,LineAlignment = StringAlignment.Center}){
                g.FillPath(fill,path);
                g.DrawPath(pen,path);
                g.DrawString(Text,Font,tb,rect,sf);
            }
        }
    }

    sealed class ModernMenuRenderer : ToolStripProfessionalRenderer {
        sealed class ModernColorTable : ProfessionalColorTable {
            public override Color MenuBorder { get { return CurrentTheme().Border; } }
            public override Color ToolStripDropDownBackground { get { return CurrentTheme().CardBg; } }
            public override Color ImageMarginGradientBegin { get { return CurrentTheme().CardBg; } }
            public override Color ImageMarginGradientMiddle { get { return CurrentTheme().CardBg; } }
            public override Color ImageMarginGradientEnd { get { return CurrentTheme().CardBg; } }
        }
        public ModernMenuRenderer():base(new ModernColorTable()){ RoundedEdges = false; }
        protected override void OnRenderToolStripBackground(ToolStripRenderEventArgs e){
            using(var br = new SolidBrush(CurrentTheme().CardBg)) e.Graphics.FillRectangle(br,e.AffectedBounds);
        }
        protected override void OnRenderToolStripBorder(ToolStripRenderEventArgs e){
            var g = e.Graphics;
            g.SmoothingMode = SmoothingMode.AntiAlias;
            using(var pen = new Pen(CurrentTheme().Border,1f)){
                g.DrawRectangle(pen,0,0,e.AffectedBounds.Width-1,e.AffectedBounds.Height-1);
            }
        }
        protected override void OnRenderMenuItemBackground(ToolStripItemRenderEventArgs e){
            var g = e.Graphics;
            g.SmoothingMode = SmoothingMode.AntiAlias;
            if(e.Item.Selected&&e.Item.Enabled){
                var th = CurrentTheme();
                var rect = new RectangleF(5,2,e.Item.Width-10,e.Item.Height-4);
                bool isDanger = (e.Item.Tag as string)=="danger";
                Color hl = isDanger ? th.MenuDangerHighlight : th.MenuHighlight;
                using(var path = CreateRoundedRect(rect,6f))
                using(var br = new SolidBrush(hl)) g.FillPath(br,path);
            }
        }
        protected override void OnRenderItemText(ToolStripItemTextRenderEventArgs e){
            var th = CurrentTheme();
            if(!e.Item.Enabled) e.TextColor = th.TextMuted;
            else if((e.Item.Tag as string)=="danger") e.TextColor = th.DangerFg;
            else e.TextColor = th.TextPrimary;
            base.OnRenderItemText(e);
        }
        protected override void OnRenderSeparator(ToolStripSeparatorRenderEventArgs e){
            int y = e.Item.Height/2;
            using(var pen = new Pen(CurrentTheme().Divider,1f)){
                e.Graphics.DrawLine(pen,10,y,e.Item.Width-10,y);
            }
        }
    }

    sealed class RoundedCardPanel : Panel {
        public RoundedCardPanel(){
            SetStyle(ControlStyles.AllPaintingInWmPaint|ControlStyles.UserPaint|ControlStyles.OptimizedDoubleBuffer|ControlStyles.ResizeRedraw,true);
            BackColor = Color.Transparent;
        }
        protected override void OnPaint(PaintEventArgs e){
            var th = CurrentTheme();
            var g = e.Graphics;
            g.SmoothingMode = SmoothingMode.AntiAlias;
            g.PixelOffsetMode = PixelOffsetMode.HighQuality;
            float s = g.DpiX/96f;
            var rect = new RectangleF(0.5f,0.5f,Width-1f,Height-1f);
            using(var path = CreateRoundedRect(rect,12f*s))
            using(var fill = new SolidBrush(th.CardBg))
            using(var pen = new Pen(th.Border,1f*s)){
                g.FillPath(fill,path);
                g.DrawPath(pen,path);
            }
            base.OnPaint(e);
        }
    }

    sealed class AccountCard : Control {
        public string AccountId;
        public string Alias;
        public string DisplayName;
        public string Initial;
        public string PlanLabel;
        public AccountUsage Usage;
        public bool IsActive;
        public bool CodexRunning;
        public bool IsCancelable;
        public bool IsBusy;
        public int PaletteIndex;
        public event Action<AccountCard,Point> MoreClicked;
        public event Action<AccountCard> SwitchClicked;
        public event Action<AccountCard> DetailsClicked;
        bool hovered,pressed,keyFocus,moreHovered,morePressed,pillHovered,pillPressed;
        RectangleF moreRect = RectangleF.Empty;
        RectangleF pillRect = RectangleF.Empty;

        bool CanClickPill(){ return Enabled&&(IsCancelable||(!IsActive&&!IsBusy)); }
        public AccountCard(){
            SetStyle(ControlStyles.AllPaintingInWmPaint|ControlStyles.UserPaint|ControlStyles.OptimizedDoubleBuffer|ControlStyles.ResizeRedraw|ControlStyles.Selectable,true);
            Cursor = Cursors.Hand;
            TabStop = true;
            DisplayName = "";
            Alias = "";
            Initial = "?";
            PlanLabel = "";
        }
        protected override void OnEnabledChanged(EventArgs e){
            base.OnEnabledChanged(e);
            Cursor = Enabled ? Cursors.Hand : Cursors.Default;
            if(!Enabled){ hovered = false; pressed = false; keyFocus = false; moreHovered = false; morePressed = false; pillHovered = false; pillPressed = false; }
            Invalidate();
        }
        protected override void OnMouseEnter(EventArgs e){ base.OnMouseEnter(e); if(Enabled){ hovered = true; Invalidate(); } }
        protected override void OnMouseLeave(EventArgs e){ base.OnMouseLeave(e); hovered = false; pressed = false; moreHovered = false; morePressed = false; pillHovered = false; pillPressed = false; Invalidate(); }
        protected override void OnMouseMove(MouseEventArgs e){
            base.OnMouseMove(e);
            if(!Enabled) return;
            bool overMore = moreRect.Contains(e.X,e.Y);
            bool overPill = CanClickPill()&&pillRect.Contains(e.X,e.Y);
            if(overMore!=moreHovered||overPill!=pillHovered){
                moreHovered = overMore;
                pillHovered = overPill;
                Invalidate();
            }
        }
        protected override void OnMouseDown(MouseEventArgs e){
            base.OnMouseDown(e);
            if(Enabled&&e.Button==MouseButtons.Left){
                keyFocus = false;
                Focus();
                if(moreRect.Contains(e.X,e.Y)) morePressed = true;
                else if(CanClickPill()&&pillRect.Contains(e.X,e.Y)) pillPressed = true;
                else pressed = true;
                Invalidate();
            }
        }
        protected override void OnMouseUp(MouseEventArgs e){
            base.OnMouseUp(e);
            if(e.Button==MouseButtons.Left){
                bool triggerMore = morePressed&&moreRect.Contains(e.X,e.Y);
                bool triggerPill = pillPressed&&CanClickPill()&&pillRect.Contains(e.X,e.Y);
                bool triggerDetails = pressed&&!moreRect.Contains(e.X,e.Y)&&!(CanClickPill()&&pillRect.Contains(e.X,e.Y))&&ClientRectangle.Contains(e.Location);
                morePressed = false; pillPressed = false; pressed = false;
                Invalidate();
                if(triggerMore){
                    if(MoreClicked!=null) MoreClicked(this,new Point((int)moreRect.Right,(int)moreRect.Bottom+4));
                }else if(triggerPill){
                    if(SwitchClicked!=null) SwitchClicked(this);
                }else if(triggerDetails&&Enabled){
                    if(DetailsClicked!=null) DetailsClicked(this);
                }
            }
        }
        protected override void OnGotFocus(EventArgs e){ base.OnGotFocus(e); if(!pressed&&!morePressed&&!pillPressed) keyFocus = (Control.MouseButtons==MouseButtons.None); Invalidate(); }
        protected override void OnLostFocus(EventArgs e){ base.OnLostFocus(e); keyFocus = false; Invalidate(); }
        protected override void OnKeyDown(KeyEventArgs e){
            base.OnKeyDown(e);
            if(Enabled&&(e.KeyCode==Keys.Space||e.KeyCode==Keys.Enter)){
                e.Handled = true;
                if(DetailsClicked!=null) DetailsClicked(this);
            }
        }
        protected override void OnPaint(PaintEventArgs e){
            var th = CurrentTheme();
            int pi = PaletteIndex%th.Accents.Length;
            Color accent = th.Accents[pi];
            Color activeBg = th.ActiveBgs[pi];
            Color softBg = th.SoftBgs[pi];

            var g = e.Graphics;
            g.SmoothingMode = SmoothingMode.AntiAlias;
            g.PixelOffsetMode = PixelOffsetMode.HighQuality;
            g.TextRenderingHint = TextRenderingHint.ClearTypeGridFit;
            float s = g.DpiX/96f;
            float inset = 1.5f*s;
            var rect = new RectangleF(inset,inset,Width-inset*2f,Height-inset*2f);
            Color bg,borderCol;
            float borderW;
            if(IsCancelable){
                bg = pressed ? th.DangerPressedBg : (hovered ? th.DangerHoverBg : th.DangerBg);
                borderCol = th.DangerBorder;
                borderW = 1.8f*s;
            }else if(!Enabled){
                bg = th.FormBg;
                borderCol = th.Border;
                borderW = 1f*s;
            }else if(IsActive){
                bg = pressed ? softBg : activeBg;
                borderCol = accent;
                borderW = 2f*s;
            }else{
                bg = pressed ? th.CardPressedBg : (hovered&&!moreHovered&&!pillHovered ? th.CardHoverBg : th.CardBg);
                borderCol = hovered ? th.BorderHover : th.Border;
                borderW = 1.2f*s;
            }
            using(var path = CreateRoundedRect(rect,12f*s))
            using(var fill = new SolidBrush(bg))
            using(var pen = new Pen(borderCol,borderW)){
                g.FillPath(fill,path);
                g.DrawPath(pen,path);
            }
            if(Focused&&keyFocus&&Enabled){
                var focusRect = new RectangleF(rect.X+3f*s,rect.Y+3f*s,rect.Width-6f*s,rect.Height-6f*s);
                using(var fp = CreateRoundedRect(focusRect,9f*s))
                using(var fpen = new Pen(Color.FromArgb(110,accent),1f*s){DashStyle = DashStyle.Dot}){
                    g.DrawPath(fpen,fp);
                }
            }
            // Top header zone
            float headerCenterY = 37f*s;
            float avD = 38f*s, avX = 18f*s, avY = headerCenterY-avD/2f;
            Color avBg,avFg;
            if(IsCancelable){
                avBg = th.DangerHoverBg; avFg = th.DangerFg;
            }else if(!Enabled){
                avBg = th.Border; avFg = th.TextMuted;
            }else if(IsActive){
                avBg = accent; avFg = th.IsDark ? Color.FromArgb(15,23,42) : Color.White;
            }else{
                avBg = softBg; avFg = accent;
            }
            using(var ab = new SolidBrush(avBg)) g.FillEllipse(ab,avX,avY,avD,avD);
            string initChar = !string.IsNullOrEmpty(Alias) ? PickInitial(Alias) : (string.IsNullOrEmpty(Initial) ? "?" : Initial);
            using(var af = new Font(Font.FontFamily,12f,FontStyle.Bold))
            using(var afb = new SolidBrush(avFg))
            using(var sfCenter = new StringFormat{Alignment = StringAlignment.Center,LineAlignment = StringAlignment.Center}){
                g.DrawString(initChar,af,afb,new RectangleF(avX,avY,avD,avD),sfCenter);
            }
            // Far-right "⋯" menu button
            float rightPad = 16f*s;
            float moreSz = 26f*s;
            moreRect = new RectangleF(Width-rightPad-moreSz,headerCenterY-moreSz/2f,moreSz,moreSz);
            if(Enabled&&!IsCancelable){
                Color mBg = morePressed ? th.CardPressedBg : (moreHovered ? th.PillHoverBg : Color.Transparent);
                if(mBg!=Color.Transparent){
                    using(var mp = CreateRoundedRect(moreRect,8f*s))
                    using(var mbr = new SolidBrush(mBg)) g.FillPath(mbr,mp);
                }
                Color dotC = moreHovered ? th.TextPrimary : th.TextSecondary;
                float d = 3f*s, cy = moreRect.Y+moreRect.Height/2f, cx = moreRect.X+moreRect.Width/2f;
                using(var db = new SolidBrush(dotC)){
                    g.FillEllipse(db,cx-6f*s-d/2f,cy-d/2f,d,d);
                    g.FillEllipse(db,cx-d/2f,cy-d/2f,d,d);
                    g.FillEllipse(db,cx+6f*s-d/2f,cy-d/2f,d,d);
                }
            }else{
                moreRect = RectangleF.Empty;
            }
            // Badge / action pill left of "⋯"
            string pillText;
            Color pillBg,pillFg,pillBorder = Color.Transparent;
            Color onAccentFg = th.IsDark ? Color.FromArgb(15,23,42) : Color.White;
            if(IsCancelable){
                pillText = T("取消切换","Cancel");
                pillBg = pillPressed ? Color.FromArgb(185,28,28) : (pillHovered ? Color.FromArgb(220,38,38) : Color.FromArgb(239,68,68));
                pillFg = Color.White;
            }else if(IsActive){
                pillText = T("当前使用","Active");
                pillBg = accent;
                pillFg = onAccentFg;
            }else if(!Enabled&&IsBusy){
                pillText = T("切换中…","Switching…");
                pillBg = th.PillBg;
                pillFg = th.TextMuted;
            }else{
                pillText = T("切换","Switch");
                if(pillPressed||pillHovered){
                    pillBg = accent; pillFg = onAccentFg;
                }else{
                    pillBg = softBg; pillFg = accent; pillBorder = Color.FromArgb(80,accent);
                }
            }
            float pillRightEdge = (moreRect!=RectangleF.Empty) ? (moreRect.X-8f*s) : (Width-rightPad);
            float pillW;
            using(var pf = new Font(Font.FontFamily,8.5f,FontStyle.Bold)){
                var sz = g.MeasureString(pillText,pf);
                pillW = Math.Max(56f*s,sz.Width+20f*s);
                float pillH = 26f*s;
                float pillX = pillRightEdge-pillW;
                float pillY = headerCenterY-pillH/2f;
                pillRect = new RectangleF(pillX,pillY,pillW,pillH);
                using(var pp = CreateRoundedRect(pillRect,13f*s))
                using(var pbr = new SolidBrush(pillBg))
                using(var ptb = new SolidBrush(pillFg))
                using(var sfCenter = new StringFormat{Alignment = StringAlignment.Center,LineAlignment = StringAlignment.Center}){
                    g.FillPath(pbr,pp);
                    if(pillBorder!=Color.Transparent){
                        using(var pb = new Pen(pillBorder,1f*s)) g.DrawPath(pb,pp);
                    }
                    g.DrawString(pillText,pf,ptb,pillRect,sfCenter);
                }
            }
            // Middle title (with optional alias) & subtitle
            float textX = avX+avD+14f*s;
            float textW = Math.Max(40f*s,pillRightEdge-pillW-textX-12f*s);
            bool hasAlias = !string.IsNullOrEmpty(Alias);
            string emailText = string.IsNullOrEmpty(DisplayName) ? T("加载中…","Loading…") : DisplayName;
            string primaryTitle = hasAlias ? Alias : emailText;
            string sub;
            Color titleCol,subCol;
            if(IsCancelable){
                sub = T("等待回复完成后切换","Will switch after reply finishes");
                titleCol = th.DangerFg;
                subCol = th.DangerBorder;
            }else if(!Enabled){
                sub = IsBusy ? T("正在切换账号…","Switching account…") : (string.IsNullOrEmpty(PlanLabel) ? T("请稍候","Please wait") : PlanLabel);
                titleCol = th.TextMuted;
                subCol = th.TextMuted;
            }else if(IsActive){
                string stateText = CodexRunning ? T("运行中","Running") : T("已选中 · 未运行","Selected · Idle");
                sub = string.IsNullOrEmpty(PlanLabel) ? stateText : (stateText+" · "+PlanLabel);
                if(hasAlias) sub = emailText+" · "+sub;
                titleCol = th.TextPrimary;
                subCol = CodexRunning&&!hasAlias ? accent : th.TextSecondary;
            }else{
                string tail = string.IsNullOrEmpty(PlanLabel) ? T("点击查看详情","Click for details") : (PlanLabel+" · "+T("点击查看详情","Click for details"));
                sub = hasAlias ? (emailText+" · "+tail) : tail;
                titleCol = th.TextPrimary;
                subCol = th.TextSecondary;
            }
            using(var tf = new Font(Font.FontFamily,10f,FontStyle.Bold))
            using(var sf = new Font(Font.FontFamily,8.35f,FontStyle.Regular))
            using(var tbr = new SolidBrush(titleCol))
            using(var sbr = new SolidBrush(subCol))
            using(var fmt = new StringFormat(StringFormatFlags.NoWrap){Trimming = StringTrimming.EllipsisCharacter,LineAlignment = StringAlignment.Center}){
                g.DrawString(primaryTitle,tf,tbr,new RectangleF(textX,headerCenterY-20f*s,textW,21f*s),fmt);
                g.DrawString(sub,sf,sbr,new RectangleF(textX,headerCenterY+2f*s,textW,18f*s),fmt);
            }
            // Divider
            float divY = 66f*s;
            Color divCol = IsActive ? Color.FromArgb(45,accent) : th.Divider;
            using(var dpen = new Pen(divCol,1f*s)) g.DrawLine(dpen,18f*s,divY,Width-18f*s,divY);

            // Quota zone
            float qTop = 74f*s;
            string errText = Usage!=null ? Usage.GetErrorText() : "";
            if(Usage==null||(Usage.Loading&&!Usage.Loaded)){
                using(var qf = new Font(Font.FontFamily,8.25f,FontStyle.Regular))
                using(var qbr = new SolidBrush(th.TextMuted))
                using(var fmt = new StringFormat{LineAlignment = StringAlignment.Center}){
                    g.DrawString(T("正在查询额度…","Fetching quota…"),qf,qbr,new RectangleF(18f*s,qTop,Width-36f*s,40f*s),fmt);
                }
            }else if(!string.IsNullOrEmpty(errText)){
                using(var qf = new Font(Font.FontFamily,8.25f,FontStyle.Regular))
                using(var qbr = new SolidBrush(th.QuotaWarnText))
                using(var fmt = new StringFormat(StringFormatFlags.NoWrap){Trimming = StringTrimming.EllipsisCharacter,LineAlignment = StringAlignment.Center}){
                    g.DrawString(errText,qf,qbr,new RectangleF(18f*s,qTop,Width-36f*s,40f*s),fmt);
                }
            }else{
                DrawQuotaRow(g,th,s,qTop,Usage.Primary,"5h",IsActive);
                DrawQuotaRow(g,th,s,qTop+22f*s,Usage.Secondary,"7d",IsActive);
            }
        }
        void DrawQuotaRow(Graphics g,ThemePalette th,float s,float y,UsageWindow win,string fallbackName,bool activeCard){
            float rowH = 18f*s;
            if(win==null) return;
            string name = FormatWindowName(win.WindowSeconds,fallbackName);
            int rem = win.RemainingPercent;
            string resetText = FormatReset(win);
            Color barCol = rem>50 ? Color.FromArgb(16,185,129) : (rem>20 ? Color.FromArgb(245,158,11) : Color.FromArgb(239,68,68));
            Color trackCol = activeCard ? th.ActiveTrackBg : th.TrackBg;
            float labelX = 18f*s, labelW = 28f*s;
            float barX = labelX+labelW+6f*s;
            float rightPad = 18f*s, infoW = 190f*s;
            float barW = Math.Max(60f*s,Width-barX-infoW-rightPad-12f*s);
            float barH = 7f*s, barY = y+(rowH-barH)/2f;
            using(var lf = new Font(Font.FontFamily,8.25f,FontStyle.Bold))
            using(var lbr = new SolidBrush(th.TextSecondary))
            using(var fmtL = new StringFormat{LineAlignment = StringAlignment.Center}){
                g.DrawString(name,lf,lbr,new RectangleF(labelX,y,labelW,rowH),fmtL);
            }
            using(var tp = CreateRoundedRect(new RectangleF(barX,barY,barW,barH),barH/2f))
            using(var tbr = new SolidBrush(trackCol)) g.FillPath(tbr,tp);
            if(rem>0){
                float fillW = Math.Max(barH,barW*(rem/100f));
                if(fillW>barW) fillW = barW;
                using(var fp = CreateRoundedRect(new RectangleF(barX,barY,fillW,barH),barH/2f))
                using(var fbr = new SolidBrush(barCol)) g.FillPath(fbr,fp);
            }
            float infoX = barX+barW+12f*s;
            string pctText = isEnglish ? (rem+"% left") : ("剩余 "+rem+"%");
            string fullInfo = string.IsNullOrEmpty(resetText) ? pctText : (pctText+" · "+resetText);
            using(var inf = new Font(Font.FontFamily,8.25f,FontStyle.Regular))
            using(var ibr = new SolidBrush(rem<=20 ? th.QuotaLowText : th.TextSecondary))
            using(var fmtR = new StringFormat(StringFormatFlags.NoWrap){Alignment = StringAlignment.Far,LineAlignment = StringAlignment.Center,Trimming = StringTrimming.EllipsisCharacter}){
                g.DrawString(fullInfo,inf,ibr,new RectangleF(infoX,y,infoW,rowH),fmtR);
            }
        }
    }

    // ==================== Dialogs (Themed, DPI-Aware) ====================
    sealed class InputDialog : Form {
        public string Value1 { get; private set; }
        public string Value2 { get; private set; }
        readonly TextBox box1,box2;
        readonly Label errLbl;
        readonly bool requireNonEmpty,requireConfirm;

        public InputDialog(string title,string prompt1,string initial1,bool isPassword,string prompt2,bool nonEmpty,float scale){
            var th = CurrentTheme();
            requireNonEmpty = nonEmpty;
            requireConfirm = !string.IsNullOrEmpty(prompt2);
            Text = title;
            Font = new Font("Microsoft YaHei UI",9.25f);
            StartPosition = FormStartPosition.CenterParent;
            FormBorderStyle = FormBorderStyle.FixedDialog;
            MaximizeBox = false;
            MinimizeBox = false;
            ShowInTaskbar = false;
            AutoScaleMode = AutoScaleMode.None;
            DoubleBuffered = true;
            KeyPreview = true;
            BackColor = th.FormBg;

            int h = requireConfirm ? 236 : 168;
            ClientSize = new Size(Sx(400,scale),Sx(h,scale));

            var lbl1 = new Label{
                Text = prompt1,
                Bounds = new Rectangle(Sx(20,scale),Sx(16,scale),Sx(360,scale),Sx(22,scale)),
                ForeColor = th.TextPrimary,
                Font = new Font("Microsoft YaHei UI",9f,FontStyle.Bold)
            };
            Controls.Add(lbl1);

            box1 = new TextBox{
                Text = initial1 ?? "",
                UseSystemPasswordChar = isPassword,
                BackColor = th.CardBg,
                ForeColor = th.TextPrimary,
                BorderStyle = BorderStyle.FixedSingle,
                Font = new Font("Microsoft YaHei UI",9.5f),
                Bounds = new Rectangle(Sx(20,scale),Sx(42,scale),Sx(360,scale),Sx(28,scale))
            };
            Controls.Add(box1);

            int nextY = 78;
            if(requireConfirm){
                var lbl2 = new Label{
                    Text = prompt2,
                    Bounds = new Rectangle(Sx(20,scale),Sx(nextY,scale),Sx(360,scale),Sx(22,scale)),
                    ForeColor = th.TextPrimary,
                    Font = new Font("Microsoft YaHei UI",9f,FontStyle.Bold)
                };
                Controls.Add(lbl2);
                box2 = new TextBox{
                    UseSystemPasswordChar = isPassword,
                    BackColor = th.CardBg,
                    ForeColor = th.TextPrimary,
                    BorderStyle = BorderStyle.FixedSingle,
                    Font = new Font("Microsoft YaHei UI",9.5f),
                    Bounds = new Rectangle(Sx(20,scale),Sx(nextY+26,scale),Sx(360,scale),Sx(28,scale))
                };
                Controls.Add(box2);
                nextY += 64;
            }

            errLbl = new Label{
                Text = "",
                Bounds = new Rectangle(Sx(20,scale),Sx(nextY,scale),Sx(360,scale),Sx(22,scale)),
                ForeColor = th.DangerFg,
                Font = new Font("Microsoft YaHei UI",8.5f)
            };
            Controls.Add(errLbl);

            int btnY = nextY+28;
            var okBtn = new SoftButton{
                Text = T("确定","OK"),
                IsToggled = true,
                Font = new Font("Microsoft YaHei UI",8.75f,FontStyle.Bold),
                Bounds = new Rectangle(Sx(208,scale),Sx(btnY,scale),Sx(82,scale),Sx(34,scale))
            };
            var cancelBtn = new SoftButton{
                Text = T("取消","Cancel"),
                Font = new Font("Microsoft YaHei UI",8.75f),
                Bounds = new Rectangle(Sx(298,scale),Sx(btnY,scale),Sx(82,scale),Sx(34,scale))
            };
            okBtn.Click += (s,e)=>TrySubmit();
            cancelBtn.Click += (s,e)=>{ DialogResult = DialogResult.Cancel; Close(); };
            Controls.Add(okBtn);
            Controls.Add(cancelBtn);

            HandleCreated += (s,e)=>ApplyTitleBarTheme(this,th.IsDark);
            Shown += (s,e)=>{ box1.Focus(); box1.SelectAll(); };
            KeyDown += (s,e)=>{
                if(e.KeyCode==Keys.Escape){ e.Handled = true; DialogResult = DialogResult.Cancel; Close(); }
                else if(e.KeyCode==Keys.Enter){ e.Handled = true; TrySubmit(); }
            };
        }
        void TrySubmit(){
            string v1 = box1.Text;
            if(requireNonEmpty&&string.IsNullOrEmpty(v1)){
                errLbl.Text = T("内容不能为空。","Value cannot be empty.");
                return;
            }
            if(requireConfirm){
                string v2 = box2.Text;
                if(v1!=v2){
                    errLbl.Text = T("两次输入不一致，请重新确认。","Values do not match.");
                    return;
                }
                Value2 = v2;
            }
            Value1 = v1;
            DialogResult = DialogResult.OK;
            Close();
        }
    }

    sealed class AccountDetailDialog : Form {
        public bool DeleteRequested;
        public bool AliasChanged;
        public AccountDetailDialog(AccountProfile prof,AccountUsage usage,bool isActive,bool canDelete,int paletteIndex,float scale){
            var th = CurrentTheme();
            int pi = paletteIndex%th.Accents.Length;
            Color accent = th.Accents[pi];
            Color softBg = th.SoftBgs[pi];
            string alias = GetAlias(prof.AccountId);

            Text = T("账号详细信息","Account Details");
            Font = new Font("Microsoft YaHei UI",9.25f);
            StartPosition = FormStartPosition.CenterParent;
            FormBorderStyle = FormBorderStyle.FixedDialog;
            MaximizeBox = false;
            MinimizeBox = false;
            ShowInTaskbar = false;
            AutoScaleMode = AutoScaleMode.None;
            DoubleBuffered = true;
            KeyPreview = true;
            BackColor = th.FormBg;
            ClientSize = new Size(Sx(496,scale),Sx(480,scale));

            // Header card (RoundedCardPanel now calls base.OnPaint!)
            var header = new RoundedCardPanel{
                Bounds = new Rectangle(Sx(18,scale),Sx(16,scale),Sx(460,scale),Sx(68,scale))
            };
            header.Paint += (s,e)=>{
                var g = e.Graphics;
                g.SmoothingMode = SmoothingMode.AntiAlias;
                g.TextRenderingHint = TextRenderingHint.ClearTypeGridFit;
                float sc = g.DpiX/96f;
                float avD = 38f*sc, avX = 16f*sc, avY = (header.Height-avD)/2f;
                Color onAcc = th.IsDark ? Color.FromArgb(15,23,42) : Color.White;
                using(var ab = new SolidBrush(isActive ? accent : softBg)) g.FillEllipse(ab,avX,avY,avD,avD);
                string initChar = !string.IsNullOrEmpty(alias) ? PickInitial(alias) : (string.IsNullOrEmpty(prof.Initial) ? "?" : prof.Initial);
                using(var af = new Font(Font.FontFamily,12f,FontStyle.Bold))
                using(var afb = new SolidBrush(isActive ? onAcc : accent))
                using(var sfC = new StringFormat{Alignment = StringAlignment.Center,LineAlignment = StringAlignment.Center}){
                    g.DrawString(initChar,af,afb,new RectangleF(avX,avY,avD,avD),sfC);
                }
                string badge = isActive ? T("当前使用","Active") : T("备用账号","Standby");
                Color badgeBg = isActive ? accent : th.PillBg;
                Color badgeFg = isActive ? onAcc : th.PillFg;
                float badgeW;
                using(var bf = new Font(Font.FontFamily,8.25f,FontStyle.Bold)){
                    badgeW = Math.Max(56f*sc,g.MeasureString(badge,bf).Width+18f*sc);
                    float bh = 24f*sc, bx = header.Width-16f*sc-badgeW, by = (header.Height-bh)/2f;
                    using(var bp = CreateRoundedRect(new RectangleF(bx,by,badgeW,bh),12f*sc))
                    using(var bbr = new SolidBrush(badgeBg))
                    using(var btb = new SolidBrush(badgeFg))
                    using(var sfC = new StringFormat{Alignment = StringAlignment.Center,LineAlignment = StringAlignment.Center}){
                        g.FillPath(bbr,bp);
                        g.DrawString(badge,bf,btb,new RectangleF(bx,by,badgeW,bh),sfC);
                    }
                }
                float tx = avX+avD+12f*sc, tw = Math.Max(40f*sc,header.Width-tx-badgeW-26f*sc);
                string headTitle = !string.IsNullOrEmpty(alias) ? alias : prof.DisplayName;
                string headSub = string.IsNullOrEmpty(prof.PlanLabel) ? T("ChatGPT 账号","ChatGPT Account") : ("ChatGPT "+prof.PlanLabel);
                if(!string.IsNullOrEmpty(alias)) headSub = prof.DisplayName+" · "+headSub;
                using(var tf = new Font(Font.FontFamily,10f,FontStyle.Bold))
                using(var sf = new Font(Font.FontFamily,8.4f,FontStyle.Regular))
                using(var tbr = new SolidBrush(th.TextPrimary))
                using(var sbr = new SolidBrush(th.TextSecondary))
                using(var fmt = new StringFormat(StringFormatFlags.NoWrap){Trimming = StringTrimming.EllipsisCharacter,LineAlignment = StringAlignment.Center}){
                    float mid = header.Height/2f;
                    g.DrawString(headTitle,tf,tbr,new RectangleF(tx,mid-19f*sc,tw,20f*sc),fmt);
                    g.DrawString(headSub,sf,sbr,new RectangleF(tx,mid+2f*sc,tw,17f*sc),fmt);
                }
            };
            Controls.Add(header);

            var rows = new List<KeyValuePair<string,string>>();
            if(!string.IsNullOrEmpty(alias)){
                rows.Add(new KeyValuePair<string,string>(T("备注","Alias"),alias));
            }
            rows.Add(new KeyValuePair<string,string>(T("邮箱","Email"),string.IsNullOrEmpty(prof.Email) ? prof.DisplayName : prof.Email));
            if(!string.IsNullOrEmpty(prof.Name)&&prof.Name!=prof.Email){
                rows.Add(new KeyValuePair<string,string>(T("名称","Name"),prof.Name));
            }
            rows.Add(new KeyValuePair<string,string>("Account ID",string.IsNullOrEmpty(prof.AccountId) ? "-" : prof.AccountId));
            if(!string.IsNullOrEmpty(prof.UserId)){
                rows.Add(new KeyValuePair<string,string>("User ID",prof.UserId));
            }
            if(!string.IsNullOrEmpty(prof.AuthProvider)){
                rows.Add(new KeyValuePair<string,string>(T("登录方式","Provider"),prof.AuthProvider));
            }
            rows.Add(new KeyValuePair<string,string>(T("令牌有效期","Token Expiry"),FormatExpiry(prof.TokenExpiresAt)));
            string uErr = usage!=null ? usage.GetErrorText() : "";
            if(usage!=null&&usage.Loaded&&string.IsNullOrEmpty(uErr)){
                if(usage.Primary!=null){
                    rows.Add(new KeyValuePair<string,string>(
                        FormatWindowName(usage.Primary.WindowSeconds,"5h")+" "+T("额度","Quota"),
                        FormatUsageDetail(usage.Primary)
                    ));
                }
                if(usage.Secondary!=null){
                    rows.Add(new KeyValuePair<string,string>(
                        FormatWindowName(usage.Secondary.WindowSeconds,"7d")+" "+T("额度","Quota"),
                        FormatUsageDetail(usage.Secondary)
                    ));
                }
            }else if(!string.IsNullOrEmpty(uErr)){
                rows.Add(new KeyValuePair<string,string>(T("额度状态","Quota Status"),uErr));
            }

            int rowStep = 34;
            int contentH = rows.Count*rowStep+16;
            var panel = new RoundedCardPanel{
                Bounds = new Rectangle(Sx(18,scale),Sx(96,scale),Sx(460,scale),Sx(contentH,scale))
            };
            panel.Paint += (s,e)=>{
                float sc = e.Graphics.DpiX/96f;
                using(var pen = new Pen(th.Divider,1f*sc)){
                    for(int i=1;i<rows.Count;i++){
                        float ly = (8+i*rowStep)*sc;
                        e.Graphics.DrawLine(pen,16f*sc,ly,panel.Width-16f*sc,ly);
                    }
                }
            };
            Controls.Add(panel);

            var kFont = new Font("Microsoft YaHei UI",8.75f,FontStyle.Bold);
            var vFont = new Font("Microsoft YaHei UI",8.75f);
            int y = 8;
            foreach(var kv in rows){
                var lblK = new Label{
                    Text = kv.Key,
                    Bounds = new Rectangle(Sx(16,scale),Sx(y+4,scale),Sx(98,scale),Sx(24,scale)),
                    BackColor = th.CardBg,
                    ForeColor = th.TextSecondary,
                    Font = kFont,
                    TextAlign = ContentAlignment.MiddleLeft
                };
                var lblV = new TextBox{
                    Text = kv.Value,
                    ReadOnly = true,
                    TabStop = false,
                    BorderStyle = BorderStyle.None,
                    BackColor = th.CardBg,
                    ForeColor = th.TextPrimary,
                    Font = vFont,
                    Bounds = new Rectangle(Sx(118,scale),Sx(y+8,scale),Sx(326,scale),Sx(20,scale))
                };
                panel.Controls.Add(lblK);
                panel.Controls.Add(lblV);
                y += rowStep;
            }
            int btnY = 96+contentH+14;
            ClientSize = new Size(Sx(496,scale),Sx(btnY+50,scale));

            var aliasBtn = new SoftButton{
                Text = T("备注","Alias"),
                Font = vFont,
                Bounds = new Rectangle(Sx(18,scale),Sx(btnY,scale),Sx(72,scale),Sx(36,scale))
            };
            aliasBtn.Click += (s,e)=>{
                using(var inp = new InputDialog(
                    T("编辑账号备注","Edit Account Alias"),
                    T("为 "+prof.DisplayName+" 设置备注（留空清除）：","Set alias for "+prof.DisplayName+" (leave empty to clear):"),
                    GetAlias(prof.AccountId),false,null,false,scale)){
                    if(inp.ShowDialog(this)==DialogResult.OK){
                        SetAlias(prof.AccountId,inp.Value1);
                        AliasChanged = true;
                        Close();
                    }
                }
            };
            Controls.Add(aliasBtn);

            var copyEmailBtn = new SoftButton{
                Text = T("复制邮箱","Copy Email"),
                Font = vFont,
                Bounds = new Rectangle(Sx(98,scale),Sx(btnY,scale),Sx(88,scale),Sx(36,scale))
            };
            copyEmailBtn.Click += (s,e)=>{
                try{ Clipboard.SetText(string.IsNullOrEmpty(prof.Email) ? prof.DisplayName : prof.Email); copyEmailBtn.Text = T("已复制","Copied"); }catch(Exception){}
            };
            Controls.Add(copyEmailBtn);

            var copyIdBtn = new SoftButton{
                Text = T("复制 ID","Copy ID"),
                Font = vFont,
                Bounds = new Rectangle(Sx(194,scale),Sx(btnY,scale),Sx(78,scale),Sx(36,scale)),
                Enabled = !string.IsNullOrEmpty(prof.AccountId)
            };
            copyIdBtn.Click += (s,e)=>{
                try{ Clipboard.SetText(prof.AccountId); copyIdBtn.Text = T("已复制","Copied"); }catch(Exception){}
            };
            Controls.Add(copyIdBtn);

            var delBtn = new SoftButton{
                Text = T("删除账号","Delete"),
                IsDanger = true,
                Font = vFont,
                Bounds = new Rectangle(Sx(314,scale),Sx(btnY,scale),Sx(82,scale),Sx(36,scale)),
                Enabled = canDelete
            };
            delBtn.Click += (s,e)=>{ DeleteRequested = true; Close(); };
            Controls.Add(delBtn);

            var closeBtn = new SoftButton{
                Text = T("关闭","Close"),
                Font = vFont,
                Bounds = new Rectangle(Sx(404,scale),Sx(btnY,scale),Sx(74,scale),Sx(36,scale))
            };
            closeBtn.Click += (s,e)=>Close();
            Controls.Add(closeBtn);

            HandleCreated += (s,e)=>ApplyTitleBarTheme(this,th.IsDark);
            Shown += (s,e)=>{ ActiveControl = closeBtn; };
            KeyDown += (s,e)=>{ if(e.KeyCode==Keys.Escape){ e.Handled = true; Close(); } };
        }
        static string FormatExpiry(long expUnix){
            if(expUnix<=0) return T("未知","Unknown");
            var dt = DateTimeOffset.FromUnixTimeSeconds(expUnix).ToLocalTime();
            long rem = expUnix-DateTimeOffset.UtcNow.ToUnixTimeSeconds();
            string stamp = dt.ToString("yyyy-MM-dd HH:mm");
            if(rem<=0) return stamp+" ("+T("已过期","Expired")+")";
            return stamp+" ("+T("有效","Valid")+")";
        }
        static string FormatUsageDetail(UsageWindow w){
            string pct = isEnglish ? (w.RemainingPercent+"% left ("+w.UsedPercent+"% used)") : ("剩余 "+w.RemainingPercent+"%（已用 "+w.UsedPercent+"%）");
            if(w.ResetAt>0){
                string resetAt = DateTimeOffset.FromUnixTimeSeconds(w.ResetAt).ToLocalTime().ToString("MM-dd HH:mm");
                return pct+" · "+T("重置 ","Reset ")+resetAt;
            }
            return pct+" · "+FormatReset(w);
        }
    }

    // ==================== Encrypted Backup (AES-256-CBC + HMAC-SHA256) ====================
    static class BackupCrypto {
        const string FormatTag = "codex-accounts-backup-v1";
        static bool FixedEquals(byte[] a,byte[] b){
            if(a==null||b==null||a.Length!=b.Length) return false;
            int diff = 0;
            for(int i=0;i<a.Length;i++) diff |= (a[i]^b[i]);
            return diff==0;
        }
        public static byte[] Encrypt(byte[] plain,string passphrase){
            byte[] salt = new byte[16];
            byte[] iv = new byte[16];
            using(var rng = RandomNumberGenerator.Create()){
                rng.GetBytes(salt);
                rng.GetBytes(iv);
            }
            byte[] encKey,macKey;
            using(var kdf = new Rfc2898DeriveBytes(passphrase,salt,100000)){
                encKey = kdf.GetBytes(32);
                macKey = kdf.GetBytes(32);
            }
            byte[] cipher;
            using(var aes = new AesManaged{KeySize = 256,BlockSize = 128,Mode = CipherMode.CBC,Padding = PaddingMode.PKCS7,Key = encKey,IV = iv})
            using(var ms = new MemoryStream())
            using(var cs = new CryptoStream(ms,aes.CreateEncryptor(),CryptoStreamMode.Write)){
                cs.Write(plain,0,plain.Length);
                cs.FlushFinalBlock();
                cipher = ms.ToArray();
            }
            byte[] mac;
            using(var h = new HMACSHA256(macKey)){
                byte[] tag = Encoding.UTF8.GetBytes(FormatTag);
                byte[] all = new byte[tag.Length+salt.Length+iv.Length+cipher.Length];
                Buffer.BlockCopy(tag,0,all,0,tag.Length);
                Buffer.BlockCopy(salt,0,all,tag.Length,salt.Length);
                Buffer.BlockCopy(iv,0,all,tag.Length+salt.Length,iv.Length);
                Buffer.BlockCopy(cipher,0,all,tag.Length+salt.Length+iv.Length,cipher.Length);
                mac = h.ComputeHash(all);
            }
            Array.Clear(encKey,0,encKey.Length);
            Array.Clear(macKey,0,macKey.Length);
            var env = new Dictionary<string,object>();
            env["format"] = FormatTag;
            env["salt"] = Convert.ToBase64String(salt);
            env["iv"] = Convert.ToBase64String(iv);
            env["data"] = Convert.ToBase64String(cipher);
            env["mac"] = Convert.ToBase64String(mac);
            return Encoding.UTF8.GetBytes(new JavaScriptSerializer().Serialize(env));
        }
        public static byte[] Decrypt(byte[] fileBytes,string passphrase){
            var env = new JavaScriptSerializer().Deserialize<Dictionary<string,object>>(Encoding.UTF8.GetString(fileBytes));
            if(env==null||GetString(env,"format")!=FormatTag)
                throw new Exception(T("无效的备份文件格式。","Invalid backup file format."));
            byte[] salt = Convert.FromBase64String(GetString(env,"salt") ?? "");
            byte[] iv = Convert.FromBase64String(GetString(env,"iv") ?? "");
            byte[] cipher = Convert.FromBase64String(GetString(env,"data") ?? "");
            byte[] expectedMac = Convert.FromBase64String(GetString(env,"mac") ?? "");
            byte[] encKey,macKey;
            using(var kdf = new Rfc2898DeriveBytes(passphrase,salt,100000)){
                encKey = kdf.GetBytes(32);
                macKey = kdf.GetBytes(32);
            }
            try{
                byte[] actualMac;
                using(var h = new HMACSHA256(macKey)){
                    byte[] tag = Encoding.UTF8.GetBytes(FormatTag);
                    byte[] all = new byte[tag.Length+salt.Length+iv.Length+cipher.Length];
                    Buffer.BlockCopy(tag,0,all,0,tag.Length);
                    Buffer.BlockCopy(salt,0,all,tag.Length,salt.Length);
                    Buffer.BlockCopy(iv,0,all,tag.Length+salt.Length,iv.Length);
                    Buffer.BlockCopy(cipher,0,all,tag.Length+salt.Length+iv.Length,cipher.Length);
                    actualMac = h.ComputeHash(all);
                }
                if(!FixedEquals(actualMac,expectedMac))
                    throw new Exception(T("密码错误或备份文件已损坏。","Wrong passphrase or corrupted backup file."));
                using(var aes = new AesManaged{KeySize = 256,BlockSize = 128,Mode = CipherMode.CBC,Padding = PaddingMode.PKCS7,Key = encKey,IV = iv})
                using(var ms = new MemoryStream(cipher))
                using(var cs = new CryptoStream(ms,aes.CreateDecryptor(),CryptoStreamMode.Read))
                using(var outMs = new MemoryStream()){
                    cs.CopyTo(outMs);
                    return outMs.ToArray();
                }
            }finally{
                Array.Clear(encKey,0,encKey.Length);
                Array.Clear(macKey,0,macKey.Length);
            }
        }
    }

    // ==================== JSON / JWT / Usage / Silent Token Refresh ====================
    static int GetInt(Dictionary<string,object> dict,string key,int fallback){
        if(dict==null||!dict.ContainsKey(key)||dict[key]==null) return fallback;
        try{ return Convert.ToInt32(dict[key]); }catch(Exception){ return fallback; }
    }
    static long GetLong(Dictionary<string,object> dict,string key,long fallback){
        if(dict==null||!dict.ContainsKey(key)||dict[key]==null) return fallback;
        try{ return Convert.ToInt64(dict[key]); }catch(Exception){ return fallback; }
    }
    static bool GetBool(Dictionary<string,object> dict,string key){
        if(dict==null||!dict.ContainsKey(key)||dict[key]==null) return false;
        try{ return Convert.ToBoolean(dict[key]); }catch(Exception){ return false; }
    }
    static string GetString(Dictionary<string,object> dict,string key){
        if(dict==null||!dict.ContainsKey(key)) return null;
        return dict[key] as string;
    }
    static Dictionary<string,object> GetDict(Dictionary<string,object> dict,string key){
        if(dict==null||!dict.ContainsKey(key)) return null;
        return dict[key] as Dictionary<string,object>;
    }
    static Dictionary<string,object> DecodeJwtPayload(string jwt){
        if(string.IsNullOrEmpty(jwt)) return null;
        try{
            var parts = jwt.Split('.');
            if(parts.Length<2) return null;
            string b64 = parts[1].Replace('-','+').Replace('_','/');
            int mod = b64.Length%4;
            if(mod==2) b64 += "==";
            else if(mod==3) b64 += "=";
            byte[] raw = Convert.FromBase64String(b64);
            try{
                return new JavaScriptSerializer().Deserialize<Dictionary<string,object>>(Encoding.UTF8.GetString(raw));
            }finally{ Array.Clear(raw,0,raw.Length); }
        }catch(Exception){ return null; }
    }
    static string FormatPlan(string raw){
        if(string.IsNullOrEmpty(raw)) return "";
        string s = raw.Trim();
        if(s.Length==0) return "";
        if(s.Length==1) return s.ToUpperInvariant();
        return char.ToUpperInvariant(s[0])+s.Substring(1).ToLowerInvariant();
    }
    static string PickInitial(string text){
        if(!string.IsNullOrEmpty(text)){
            foreach(char c in text.Trim()){
                if(char.IsLetterOrDigit(c)) return char.ToUpperInvariant(c).ToString();
            }
        }
        return "?";
    }
    static string FormatWindowName(int seconds,string fallback){
        if(seconds>=86400) return ((int)Math.Round(seconds/86400.0))+"d";
        if(seconds>=3600) return ((int)Math.Round(seconds/3600.0))+"h";
        if(seconds>=60) return ((int)Math.Round(seconds/60.0))+"m";
        return fallback;
    }
    static string FormatReset(UsageWindow w){
        if(w==null) return "";
        long rem = w.ResetAt>0 ? (w.ResetAt-DateTimeOffset.UtcNow.ToUnixTimeSeconds()) : w.ResetAfterSeconds;
        if(rem<=0) return T("即将重置","Resetting");
        if(rem>=86400){
            int d = (int)(rem/86400);
            int h = (int)((rem%86400)/3600);
            string dur = h>0 ? (d+"d "+h+"h") : (d+"d");
            return isEnglish ? ("resets in "+dur) : (dur+"后重置");
        }
        if(rem>=3600){
            int h = (int)(rem/3600);
            int m = (int)((rem%3600)/60);
            string dur = m>0 ? (h+"h "+m+"m") : (h+"h");
            return isEnglish ? ("resets in "+dur) : (dur+"后重置");
        }
        int mins = Math.Max(1,(int)(rem/60));
        return isEnglish ? ("resets in "+mins+"m") : (mins+"m后重置");
    }
    static UsageWindow ParseWindow(Dictionary<string,object> w){
        if(w==null) return null;
        return new UsageWindow{
            UsedPercent = GetInt(w,"used_percent",0),
            WindowSeconds = GetInt(w,"limit_window_seconds",0),
            ResetAfterSeconds = GetInt(w,"reset_after_seconds",0),
            ResetAt = GetLong(w,"reset_at",0)
        };
    }
    static AccountProfile ReadProfile(byte[] bytes,string fallback){
        string display = null, email = null, name = null, plan = null, accId = null, userId = null, provider = null;
        long exp = 0;
        try{
            var obj = new JavaScriptSerializer().Deserialize<Dictionary<string,object>>(Encoding.UTF8.GetString(bytes));
            var tokens = GetDict(obj,"tokens");
            if(tokens!=null){
                accId = GetString(tokens,"account_id");
                var idPayload = DecodeJwtPayload(GetString(tokens,"id_token"));
                var accPayload = DecodeJwtPayload(GetString(tokens,"access_token"));
                var accProfile = GetDict(accPayload,"https://api.openai.com/profile");
                var idAuth = GetDict(idPayload,"https://api.openai.com/auth");
                var accAuth = GetDict(accPayload,"https://api.openai.com/auth");
                email = GetString(idPayload,"email");
                if(string.IsNullOrEmpty(email)) email = GetString(accProfile,"email");
                name = GetString(idPayload,"name");
                if(string.IsNullOrEmpty(name)) name = GetString(accProfile,"name");
                userId = GetString(accAuth,"user_id");
                if(string.IsNullOrEmpty(userId)) userId = GetString(idAuth,"user_id");
                provider = GetString(idPayload,"auth_provider");
                exp = GetLong(accPayload,"exp",0);
                if(exp<=0) exp = GetLong(idPayload,"exp",0);
                display = email;
                if(string.IsNullOrEmpty(display)) display = name;
                if(string.IsNullOrEmpty(display)&&!string.IsNullOrEmpty(accId)){
                    display = accId.Length>12 ? accId.Substring(0,8)+"…" : accId;
                }
                plan = GetString(idAuth,"chatgpt_plan_type");
                if(string.IsNullOrEmpty(plan)) plan = GetString(accAuth,"chatgpt_plan_type");
            }
        }catch(Exception){}
        if(string.IsNullOrEmpty(display)) display = fallback;
        return new AccountProfile{
            AccountId = accId ?? "",
            DisplayName = display,
            Email = email ?? "",
            Name = name ?? "",
            UserId = userId ?? "",
            AuthProvider = provider ?? "",
            TokenExpiresAt = exp,
            Initial = PickInitial(display),
            PlanLabel = FormatPlan(plan)
        };
    }

    static byte[] TryRefreshOAuthToken(byte[] authBytes){
        try{
            var serializer = new JavaScriptSerializer();
            var obj = serializer.Deserialize<Dictionary<string,object>>(Encoding.UTF8.GetString(authBytes));
            var tokens = GetDict(obj,"tokens");
            string refreshToken = GetString(tokens,"refresh_token");
            if(string.IsNullOrEmpty(refreshToken)) return null;

            var bodyObj = new Dictionary<string,object>();
            bodyObj["client_id"] = OAuthClientId;
            bodyObj["grant_type"] = "refresh_token";
            bodyObj["refresh_token"] = refreshToken;
            byte[] reqBody = Encoding.UTF8.GetBytes(serializer.Serialize(bodyObj));

            var req = (HttpWebRequest)WebRequest.Create(OAuthRefreshUrl);
            req.Method = "POST";
            req.Timeout = 15000;
            req.ReadWriteTimeout = 15000;
            req.ContentType = "application/json";
            req.Accept = "application/json";
            req.UserAgent = "codex_cli_rs/0.1.0 (Windows 10.0; x86_64)";
            req.ContentLength = reqBody.Length;
            using(var s = req.GetRequestStream()) s.Write(reqBody,0,reqBody.Length);

            string respBody;
            using(var resp = (HttpWebResponse)req.GetResponse())
            using(var reader = new StreamReader(resp.GetResponseStream(),Encoding.UTF8)){
                respBody = reader.ReadToEnd();
            }
            var data = serializer.Deserialize<Dictionary<string,object>>(respBody);
            string newAccess = GetString(data,"access_token");
            string newId = GetString(data,"id_token");
            string newRefresh = GetString(data,"refresh_token");
            if(string.IsNullOrEmpty(newAccess)) return null;

            tokens["access_token"] = newAccess;
            if(!string.IsNullOrEmpty(newId)) tokens["id_token"] = newId;
            if(!string.IsNullOrEmpty(newRefresh)) tokens["refresh_token"] = newRefresh;
            obj["last_refresh"] = DateTime.UtcNow.ToString("yyyy-MM-ddTHH:mm:ss.fffZ",CultureInfo.InvariantCulture);

            byte[] updatedBytes = Encoding.UTF8.GetBytes(serializer.Serialize(obj));
            // Persist refreshed token safely into DPAPI vault
            lock(vaultLock){
                if(File.Exists(vault)){
                    var store = Accounts.Load(vault);
                    store.Upsert(vault,updatedBytes);
                }
            }
            return updatedBytes;
        }catch(Exception){
            return null;
        }
    }

    static AccountUsage FetchUsageCore(byte[] authBytes,out int httpStatus){
        httpStatus = 0;
        try{
            var obj = new JavaScriptSerializer().Deserialize<Dictionary<string,object>>(Encoding.UTF8.GetString(authBytes));
            var tokens = GetDict(obj,"tokens");
            string token = GetString(tokens,"access_token");
            string accountId = GetString(tokens,"account_id");
            if(string.IsNullOrEmpty(token)) return new AccountUsage{Loaded = true,ErrorKind = UsageErrorKind.MissingToken};
            var req = (HttpWebRequest)WebRequest.Create("https://chatgpt.com/backend-api/wham/usage");
            req.Method = "GET";
            req.Timeout = 12000;
            req.ReadWriteTimeout = 12000;
            req.Accept = "application/json";
            req.UserAgent = "codex_cli_rs/0.1.0 (Windows 10.0; x86_64)";
            req.Headers["Authorization"] = "Bearer "+token;
            if(!string.IsNullOrEmpty(accountId)) req.Headers["chatgpt-account-id"] = accountId;
            string body;
            using(var resp = (HttpWebResponse)req.GetResponse())
            using(var reader = new StreamReader(resp.GetResponseStream(),Encoding.UTF8)){
                httpStatus = (int)resp.StatusCode;
                body = reader.ReadToEnd();
            }
            var data = new JavaScriptSerializer().Deserialize<Dictionary<string,object>>(body);
            var rl = GetDict(data,"rate_limit");
            if(rl==null) return new AccountUsage{Loaded = true,ErrorKind = UsageErrorKind.NoData};
            var primary = ParseWindow(GetDict(rl,"primary_window"));
            var secondary = ParseWindow(GetDict(rl,"secondary_window"));
            if(primary==null&&secondary==null) return new AccountUsage{Loaded = true,ErrorKind = UsageErrorKind.NoData};
            return new AccountUsage{
                Loaded = true,
                ErrorKind = UsageErrorKind.None,
                LimitReached = GetBool(rl,"limit_reached"),
                Primary = primary,
                Secondary = secondary
            };
        }catch(WebException ex){
            var resp = ex.Response as HttpWebResponse;
            if(resp!=null){
                httpStatus = (int)resp.StatusCode;
                resp.Close();
                if(httpStatus==401) return new AccountUsage{Loaded = true,ErrorKind = UsageErrorKind.TokenExpired,HttpCode = 401};
                return new AccountUsage{Loaded = true,ErrorKind = UsageErrorKind.HttpError,HttpCode = httpStatus};
            }
            return new AccountUsage{Loaded = true,ErrorKind = UsageErrorKind.NetworkError};
        }catch(Exception){
            return new AccountUsage{Loaded = true,ErrorKind = UsageErrorKind.ParseError};
        }
    }

    static AccountUsage FetchUsage(byte[] authBytes){
        // Proactively refresh if access_token is within 5 minutes of expiry
        byte[] current = authBytes;
        try{
            var prof = ReadProfile(current,"");
            if(prof.TokenExpiresAt>0 && prof.TokenExpiresAt <= DateTimeOffset.UtcNow.ToUnixTimeSeconds()+300){
                var refreshed = TryRefreshOAuthToken(current);
                if(refreshed!=null) current = refreshed;
            }
        }catch(Exception){}

        int code;
        var res = FetchUsageCore(current,out code);
        if(code==401){
            var refreshed = TryRefreshOAuthToken(current);
            if(refreshed!=null){
                res = FetchUsageCore(refreshed,out code);
            }
        }
        return res;
    }

    // ==================== DPAPI Multi-Account Vault ====================
    static string Account(byte[] bytes){
        try{
            var obj = new JavaScriptSerializer().Deserialize<Dictionary<string,object>>(Encoding.UTF8.GetString(bytes));
            var tokens = (Dictionary<string,object>)obj["tokens"];
            if((string)obj["auth_mode"]=="chatgpt"&&!string.IsNullOrEmpty((string)tokens["access_token"])&&
                !string.IsNullOrEmpty((string)tokens["account_id"])) return (string)tokens["account_id"];
        }catch(Exception){}
        throw new Exception(T("请在 Codex 完成 ChatGPT 登录后重试。","Please sign in with ChatGPT in Codex first."));
    }
    static void Atomic(string path,byte[] data){
        string dir = Path.GetDirectoryName(path);
        if(!string.IsNullOrEmpty(dir)&&!Directory.Exists(dir)) Directory.CreateDirectory(dir);
        string temp = path+"."+Guid.NewGuid().ToString("N")+".tmp";
        try{
            using(var stream = new FileStream(temp,FileMode.CreateNew,FileAccess.Write,FileShare.None)){
                stream.Write(data,0,data.Length);
                stream.Flush(true);
            }
            if(File.Exists(path)) File.Replace(temp,path,null);
            else File.Move(temp,path);
        }finally{ if(File.Exists(temp)) File.Delete(temp); }
    }

    class Accounts {
        public List<byte[]> Items = new List<byte[]>();
        public int FindIndexById(string id){
            for(int i=0;i<Items.Count;i++){
                if(Account(Items[i])==id) return i;
            }
            return -1;
        }
        public void Save(string file){
            if(Items.Count==0) throw new Exception(T("账号列表不能为空。","Account list cannot be empty."));
            var seen = new HashSet<string>(StringComparer.Ordinal);
            foreach(var item in Items){
                string id = Account(item);
                if(!seen.Add(id)) throw new Exception(T("检测到重复的登录账号。","Duplicate account detected."));
            }
            var encoded = Items.Select(Convert.ToBase64String).ToArray();
            byte[] plain = Encoding.UTF8.GetBytes(new JavaScriptSerializer().Serialize(encoded));
            try{
                byte[] cipher = ProtectedData.Protect(plain,null,DataProtectionScope.CurrentUser);
                if(!ProtectedData.Unprotect(cipher,null,DataProtectionScope.CurrentUser).SequenceEqual(plain))
                    throw new Exception(T("Windows 登录信息加密校验失败。","Windows DPAPI encryption verification failed."));
                Atomic(file,cipher);
            }finally{ Array.Clear(plain,0,plain.Length); }
        }
        public static Accounts Load(string file){
            byte[] plain = ProtectedData.Unprotect(File.ReadAllBytes(file),null,DataProtectionScope.CurrentUser);
            try{
                var parts = new JavaScriptSerializer().Deserialize<string[]>(Encoding.UTF8.GetString(plain));
                var list = new List<byte[]>();
                foreach(var part in parts) list.Add(Convert.FromBase64String(part));
                return new Accounts{Items = list};
            }finally{ Array.Clear(plain,0,plain.Length); }
        }
        public bool Upsert(string file,byte[] newData){
            string id = Account(newData);
            int idx = FindIndexById(id);
            if(idx>=0){
                Items[idx] = newData;
                Save(file);
                return false;
            }
            Items.Add(newData);
            Save(file);
            return true;
        }
        public bool MoveById(string file,string targetId,int delta){
            int idx = FindIndexById(targetId);
            int next = idx+delta;
            if(idx<0||next<0||next>=Items.Count) return false;
            var tmp = Items[idx];
            Items[idx] = Items[next];
            Items[next] = tmp;
            Save(file);
            return true;
        }
        public void RemoveById(string file,string targetId){
            if(Items.Count<=1) throw new Exception(T("至少需要保留一个账号。","At least one account must remain."));
            int idx = FindIndexById(targetId);
            if(idx<0) return;
            Items.RemoveAt(idx);
            Save(file);
        }
        public void SelectById(string file,string login,string targetId){
            byte[] previous = File.Exists(login) ? File.ReadAllBytes(login) : null;
            if(previous!=null){
                try{
                    string oldId = Account(previous);
                    if(oldId==targetId) return;
                    int oldIdx = FindIndexById(oldId);
                    if(oldIdx>=0) Items[oldIdx] = previous;
                    else Items.Add(previous);
                }catch(Exception){}
            }
            int targetIdx = FindIndexById(targetId);
            if(targetIdx<0) throw new Exception(T("找不到目标账号，请刷新后重试。","Target account not found. Please refresh and retry."));
            Save(file);
            if(previous!=null&&File.Exists(login)&&!File.ReadAllBytes(login).SequenceEqual(previous))
                throw new Exception(T("登录状态刚刚更新，请重新切换。","Login state just changed. Please retry switching."));
            Atomic(login,Items[targetIdx]);
        }
    }

    static Accounts LoadOrInitStore(){
        lock(vaultLock){
            if(!File.Exists(vault)){
                var list = new List<byte[]>();
                if(File.Exists(auth)){
                    try{
                        var aBytes = File.ReadAllBytes(auth);
                        Account(aBytes);
                        list.Add(aBytes);
                    }catch(Exception){}
                }
                if(list.Count==0) return new Accounts{Items = list};
                var init = new Accounts{Items = list};
                init.Save(vault);
                return init;
            }
            return Accounts.Load(vault);
        }
    }

    static List<AccountProfile> ReadAllProfiles(Accounts store){
        var list = new List<AccountProfile>();
        for(int i=0;i<store.Items.Count;i++){
            list.Add(ReadProfile(store.Items[i],T("账号 ","Account ")+(i+1)));
        }
        return list;
    }

    // ==================== Main Form State ====================
    static readonly ModernMenuRenderer modernMenuRenderer = new ModernMenuRenderer();
    readonly StatusBanner status = new StatusBanner();
    readonly SoftButton addBtn = new SoftButton();
    readonly SoftButton refreshBtn = new SoftButton();
    readonly SoftButton pinBtn = new SoftButton();
    readonly SoftButton themeBtn = new SoftButton();
    readonly SoftButton langBtn = new SoftButton();
    readonly SoftButton menuBtn = new SoftButton();
    readonly Panel cardHost = new Panel();
    readonly List<AccountCard> cards = new List<AccountCard>();
    readonly Dictionary<string,AccountUsage> usageCache = new Dictionary<string,AccountUsage>(StringComparer.Ordinal);
    readonly ToolTip tip = new ToolTip{AutoPopDelay = 6000,InitialDelay = 350,ReshowDelay = 150};
    readonly System.Windows.Forms.Timer poll = new System.Windows.Forms.Timer{Interval = 1800};
    readonly System.Windows.Forms.Timer quotaTimer = new System.Windows.Forms.Timer{Interval = 300000}; // 5 min silent refresh
    readonly NotifyIcon trayIcon = new NotifyIcon();
    readonly ContextMenuStrip trayMenu;
    readonly ContextMenuStrip appMenu;
    List<AccountProfile> profiles = new List<AccountProfile>();
    string lastActiveId;
    float dpiScale = 1f;
    bool switching,checking,refreshingUsage,adding,exiting,trayHintShown;
    int generation;
    long statusHoldUntil;
    CancellationTokenSource waiting,addingCts;
    string pending;
    EventWaitHandle showSignal;
    volatile bool stopWatcher;

    string LabelOf(string accountId){
        string alias = GetAlias(accountId);
        if(!string.IsNullOrEmpty(alias)) return alias;
        if(profiles!=null){
            var found = profiles.FirstOrDefault(p=>p.AccountId==accountId);
            if(found!=null&&!string.IsNullOrEmpty(found.DisplayName)) return found.DisplayName;
        }
        return string.IsNullOrEmpty(accountId) ? T("该账号","account") : (accountId.Length>10 ? accountId.Substring(0,8)+"…" : accountId);
    }

    void WaitForIdle(List<Host> closing,string targetId,CancellationToken token){
        int idle = 0;
        while(idle<2){
            token.ThrowIfCancellationRequested();
            if(closing.Any(BusyHost)){
                idle = 0;
                Waiting(targetId,T("正在回复，完成后自动切换到 "+LabelOf(targetId)+"。","Waiting for reply to finish before switching to "+LabelOf(targetId)+"."));
                token.WaitHandle.WaitOne(1600);
            }else{
                idle++;
                if(idle==1) token.WaitHandle.WaitOne(850);
            }
        }
    }
    void ExitProfiles(List<Host> closing,string targetId,CancellationToken token){
        if(closing.Count==0) return;
        WaitForIdle(closing,targetId,token);
        foreach(var h in closing){
            token.ThrowIfCancellationRequested();
            if(h.Process.HasExited) continue;
            var found = Inspect().FirstOrDefault(x=>SameInstance(h,x));
            if(found==null){
                if(h.Process.HasExited) continue;
                throw new Exception(T("实例已变化，已停止切换。","Codex instance changed. Switch aborted."));
            }
            if(BusyHost(found)) WaitForIdle(closing,targetId,token);
            if(h.Process.HasExited) continue;
            token.ThrowIfCancellationRequested();
            ShowStatus(T("正在关闭当前正在运行的 Codex…","Closing running Codex instance…"),StatusKind.Working);
            try{ RequestExit(h.Process); }
            catch(InvalidOperationException){ if(!h.Process.HasExited) throw; }
            if(!h.Process.WaitForExit(12000)) throw new Exception(T("Codex 未能正常退出，已暂停切换。","Codex did not exit cleanly. Switch paused."));
        }
        if(token.WaitHandle.WaitOne(900)) token.ThrowIfCancellationRequested();
    }

    static AccountSnapshot InspectSnapshot(List<Host> hosts){
        var store = LoadOrInitStore();
        var profs = ReadAllProfiles(store);
        if(profs.Count==0&&!File.Exists(auth)){
            return new AccountSnapshot{
                ActiveId = null,IsRunning = hosts.Count>0,Kind = StatusKind.Idle,
                Message = T("尚未登录账号，点击上方「+ 添加账号」开始使用","No accounts yet. Click '+ Add' to sign in"),
                Profiles = profs
            };
        }
        string activeId = null;
        if(File.Exists(auth)){
            try{
                byte[] currentBytes = File.ReadAllBytes(auth);
                activeId = Account(currentBytes);
                if(profs.All(p=>p.AccountId!=activeId)){
                    lock(vaultLock){
                        store.Upsert(vault,currentBytes);
                    }
                    profs = ReadAllProfiles(store);
                }
            }catch(Exception){}
        }
        var activeProf = activeId!=null ? profs.FirstOrDefault(p=>p.AccountId==activeId) : null;
        string alias = activeId!=null ? GetAlias(activeId) : "";
        string name = !string.IsNullOrEmpty(alias) ? alias : (activeProf!=null ? activeProf.DisplayName : T("未选中账号","No active account"));
        bool running = hosts.Count>0;
        string msg = activeId==null
            ? T("当前未登录 Codex，点击下方账号的「切换」启用","Not signed in. Click Switch on any account below")
            : (name+(running ? T(" 正在运行"," is running") : T(" 已选中 · Codex 已退出"," selected · Codex exited")));
        return new AccountSnapshot{
            ActiveId = activeId,IsRunning = running,
            Kind = activeId==null ? StatusKind.Idle : (running ? StatusKind.Running : StatusKind.Idle),
            Message = msg,
            Profiles = profs
        };
    }

    void ShowStatus(string msg,StatusKind kind,int holdMs=0){
        if(IsDisposed||Disposing) return;
        if(InvokeRequired){ BeginInvoke((Action)(()=>ShowStatus(msg,kind,holdMs))); return; }
        if(holdMs>0) statusHoldUntil = Environment.TickCount+holdMs;
        status.SetState(msg,kind);
    }

    void ApplyThemeAndLanguage(){
        var th = CurrentTheme();
        BackColor = th.FormBg;
        cardHost.BackColor = th.FormBg;
        ApplyTitleBarTheme(this,th.IsDark);

        Text = T("Codex 账号切换","Codex Account Switcher");
        trayIcon.Text = T("Codex 账号切换","Codex Account Switcher");
        addBtn.Text = adding ? T("取消添加","Cancel") : T("+ 添加账号","+ Add");
        refreshBtn.Text = refreshingUsage ? T("刷新中…","Loading…") : T("刷新额度","Refresh");
        pinBtn.Text = T("置顶","Pin");
        pinBtn.IsToggled = settings.AlwaysOnTop;
        TopMost = settings.AlwaysOnTop;

        string thLabel = settings.Theme=="dark" ? T("深色","Dark") : (settings.Theme=="light" ? T("浅色","Light") : T("自动","Auto"));
        themeBtn.Text = thLabel;
        langBtn.Text = isEnglish ? "中文" : "EN";
        menuBtn.Text = "⋯";

        tip.SetToolTip(pinBtn,settings.AlwaysOnTop ? T("取消窗口置顶","Unpin window") : T("窗口置顶","Always on top"));
        tip.SetToolTip(themeBtn,T("切换主题：自动 / 浅色 / 深色","Theme: Auto / Light / Dark"));
        tip.SetToolTip(langBtn,T("切换为英文界面","Switch to Chinese"));
        tip.SetToolTip(menuBtn,T("更多选项：导入/备份/托盘设置","More: Import, Backup, Tray settings"));

        status.Invalidate();
        addBtn.Invalidate();
        refreshBtn.Invalidate();
        pinBtn.Invalidate();
        themeBtn.Invalidate();
        langBtn.Invalidate();
        menuBtn.Invalidate();

        foreach(var c in cards){
            tip.SetToolTip(c,c.DisplayName+T("（点击查看详情，点「切换」切换账号）"," (Click for details, click Switch to switch)"));
            c.Invalidate();
        }
        // Invalidate empty-state placeholder if present
        foreach(Control ctrl in cardHost.Controls) ctrl.Invalidate();
        UpdateState();
    }

    void CycleTheme(){
        if(settings.Theme=="system") settings.Theme = "light";
        else if(settings.Theme=="light") settings.Theme = "dark";
        else settings.Theme = "system";
        SaveSettings();
        ApplyThemeAndLanguage();
    }
    void TogglePin(){
        settings.AlwaysOnTop = !settings.AlwaysOnTop;
        SaveSettings();
        ApplyThemeAndLanguage();
    }
    void ToggleLanguage(){
        settings.Language = isEnglish ? "zh" : "en";
        SaveSettings();
        ApplyThemeAndLanguage();
    }

    void DisposeCards(){
        foreach(var old in cards){
            var m = old.ContextMenuStrip;
            old.ContextMenuStrip = null;
            if(m!=null) m.Dispose();
            old.Dispose();
        }
        cards.Clear();
        foreach(Control c in cardHost.Controls) c.Dispose();
        cardHost.Controls.Clear();
    }

    void SyncCardsLayout(List<AccountProfile> profs,string activeId,bool running){
        lastActiveId = activeId;
        int count = profs.Count;
        int cardH = 128, gap = 12;
        int maxWorkH = Screen.FromControl(this).WorkingArea.Height - Sx(90,dpiScale);
        int maxHostH = Math.Max(Sx(150,dpiScale),maxWorkH - Sx(130,dpiScale));
        int desiredRows = Math.Min(Math.Max(count,1),3);
        int desiredHostH = Sx(desiredRows*cardH+(desiredRows-1)*gap+10,dpiScale);
        int actualHostH = Math.Min(desiredHostH,maxHostH);
        int fullContentH = count>0 ? Sx(count*cardH+(count-1)*gap+8,dpiScale) : Sx(128,dpiScale);
        bool needScroll = fullContentH > actualHostH;

        int sbW = needScroll ? (SystemInformation.VerticalScrollBarWidth + Sx(6,dpiScale)) : 0;
        int hostW = Sx(520,dpiScale) + (needScroll ? Sx(4,dpiScale) : 0);
        int cardW = Math.Max(Sx(360,dpiScale),Sx(520,dpiScale) - sbW);
        int targetClientH = Sx(112,dpiScale) + actualHostH + Sx(16,dpiScale);

        if(ClientSize.Height!=targetClientH||ClientSize.Width!=Sx(560,dpiScale)){
            ClientSize = new Size(Sx(560,dpiScale),targetClientH);
        }
        cardHost.Bounds = new Rectangle(Sx(20,dpiScale),Sx(112,dpiScale),hostW,actualHostH);
        cardHost.AutoScroll = needScroll;

        if(count==0){
            if(cards.Count>0||cardHost.Controls.Count==0){
                cardHost.SuspendLayout();
                DisposeCards();
                var emptyCard = new RoundedCardPanel{
                    Bounds = new Rectangle(0,0,Sx(520,dpiScale),Sx(124,dpiScale))
                };
                emptyCard.Paint += (s,e)=>{
                    var th = CurrentTheme();
                    var g = e.Graphics;
                    g.TextRenderingHint = TextRenderingHint.ClearTypeGridFit;
                    float sc = g.DpiX/96f;
                    using(var f1 = new Font(Font.FontFamily,10f,FontStyle.Bold))
                    using(var f2 = new Font(Font.FontFamily,8.75f))
                    using(var b1 = new SolidBrush(th.TextPrimary))
                    using(var b2 = new SolidBrush(th.TextSecondary))
                    using(var sf = new StringFormat{Alignment = StringAlignment.Center,LineAlignment = StringAlignment.Center}){
                        g.DrawString(T("尚未登记任何 Codex 账号","No Codex Accounts Yet"),f1,b1,new RectangleF(16*sc,28*sc,emptyCard.Width-32*sc,26*sc),sf);
                        g.DrawString(T("点击上方「+ 添加账号」登录，或在「⋯」菜单导入 auth.json / 备份","Click '+ Add' above to sign in, or use '⋯' to import auth.json / backup"),f2,b2,new RectangleF(16*sc,60*sc,emptyCard.Width-32*sc,36*sc),sf);
                    }
                };
                cardHost.Controls.Add(emptyCard);
                cardHost.ResumeLayout(true);
            }
            return;
        }

        bool needRebuild = (cards.Count!=count)||(cardHost.Controls.Count!=count);
        if(!needRebuild){
            for(int i=0;i<count;i++){
                if(cards[i].AccountId!=profs[i].AccountId||cards[i].Width!=cardW){ needRebuild = true; break; }
            }
        }
        if(needRebuild){
            cardHost.SuspendLayout();
            DisposeCards();
            for(int i=0;i<count;i++){
                var p = profs[i];
                string targetId = p.AccountId;
                var card = new AccountCard{
                    AccountId = targetId,
                    Bounds = new Rectangle(0,Sx(i*(cardH+gap),dpiScale),cardW,Sx(cardH,dpiScale)),
                    Alias = GetAlias(targetId),
                    DisplayName = p.DisplayName,
                    Initial = p.Initial,
                    PlanLabel = p.PlanLabel,
                    PaletteIndex = i,
                    Font = Font
                };
                AccountUsage cached;
                if(usageCache.TryGetValue(targetId,out cached)) card.Usage = cached;
                card.SwitchClicked += (c)=>Choose(targetId);
                card.DetailsClicked += (c)=>ShowAccountDetails(targetId);
                card.MoreClicked += (c,pt)=>{ if(c.ContextMenuStrip!=null) c.ContextMenuStrip.Show(c,pt,ToolStripDropDownDirection.BelowLeft); };
                AttachCardContextMenu(card,targetId);
                cards.Add(card);
                cardHost.Controls.Add(card);
            }
            cardHost.ResumeLayout(true);
        }
        for(int i=0;i<cards.Count&&i<profs.Count;i++){
            var p = profs[i];
            var card = cards[i];
            card.Alias = GetAlias(p.AccountId);
            card.DisplayName = p.DisplayName;
            card.Initial = p.Initial;
            card.PlanLabel = p.PlanLabel;
            card.PaletteIndex = i;
            card.IsActive = (activeId==p.AccountId);
            card.CodexRunning = running;
            card.IsCancelable = (pending==p.AccountId);
            card.IsBusy = switching;
            card.Enabled = (!switching&&!adding)||(pending==p.AccountId);
            AccountUsage cached;
            if(usageCache.TryGetValue(p.AccountId,out cached)) card.Usage = cached;
            tip.SetToolTip(card,p.DisplayName+T("（点击查看详情，点「切换」切换账号）"," (Click for details, click Switch to switch)"));
            card.Invalidate();
        }
    }

    // ==================== Card Actions (Details / Alias / Reorder / Delete) ====================
    void ShowAccountDetails(string targetId){
        var prof = profiles.FirstOrDefault(p=>p.AccountId==targetId);
        if(prof==null) return;
        AccountUsage u;
        usageCache.TryGetValue(targetId,out u);
        var card = cards.FirstOrDefault(c=>c.AccountId==targetId);
        bool isAct = (card!=null&&card.IsActive);
        bool canDel = !switching&&!adding&&cards.Count>1&&!isAct;
        int pi = card!=null ? card.PaletteIndex : 0;
        using(var dlg = new AccountDetailDialog(prof,u,isAct,canDel,pi,dpiScale)){
            dlg.ShowDialog(this);
            if(dlg.AliasChanged) UpdateState();
            if(dlg.DeleteRequested) RemoveAccount(targetId);
        }
    }
    void EditAccountAlias(string targetId){
        var prof = profiles.FirstOrDefault(p=>p.AccountId==targetId);
        if(prof==null) return;
        using(var inp = new InputDialog(
            T("编辑账号备注","Edit Account Alias"),
            T("为 "+prof.DisplayName+" 设置备注（留空清除）：","Set alias for "+prof.DisplayName+" (leave empty to clear):"),
            GetAlias(targetId),false,null,false,dpiScale)){
            if(inp.ShowDialog(this)==DialogResult.OK){
                SetAlias(targetId,inp.Value1);
                UpdateState();
                ShowStatus(T("备注已更新","Alias updated"),StatusKind.Running,2500);
            }
        }
    }
    void MoveAccount(string targetId,int delta){
        if(switching||adding) return;
        try{
            bool moved;
            lock(vaultLock){
                var store = LoadOrInitStore();
                moved = store.MoveById(vault,targetId,delta);
            }
            if(moved) UpdateState();
        }catch(Exception ex){
            ShowStatus(ex.Message,StatusKind.Error,5000);
        }
    }
    void RemoveAccount(string targetId){
        if(switching||adding) return;
        string name = LabelOf(targetId);
        var ans = MessageBox.Show(
            T("确定要从切换器中删除账号 "+name+" 吗？\n（仅删除本地登记，不会影响账号本身）","Remove account "+name+" from switcher?\n(Only removes local entry; your ChatGPT account is unaffected.)"),
            T("删除账号","Delete Account"),
            MessageBoxButtons.YesNo,
            MessageBoxIcon.Question
        );
        if(ans!=DialogResult.Yes) return;
        try{
            lock(vaultLock){
                var store = LoadOrInitStore();
                store.RemoveById(vault,targetId);
            }
            SetAlias(targetId,"");
            usageCache.Remove(targetId);
            UpdateState();
            ShowStatus(T("已删除账号 ","Removed account ")+name,StatusKind.Idle,3500);
        }catch(Exception ex){
            ShowStatus(ex.Message,StatusKind.Error,5000);
        }
    }

    void AttachCardContextMenu(AccountCard card,string targetId){
        var menu = new ContextMenuStrip{
            Renderer = modernMenuRenderer,
            ShowImageMargin = false,
            Font = new Font("Microsoft YaHei UI",9f),
            Padding = new Padding(2,4,2,4)
        };
        var detailItem = new ToolStripMenuItem{Padding = new Padding(8,5,14,5)};
        detailItem.Click += (s,e)=>ShowAccountDetails(targetId);
        var aliasItem = new ToolStripMenuItem{Padding = new Padding(8,5,14,5)};
        aliasItem.Click += (s,e)=>EditAccountAlias(targetId);
        var copyItem = new ToolStripMenuItem{Padding = new Padding(8,5,14,5)};
        copyItem.Click += (s,e)=>{
            try{
                var p = profiles.FirstOrDefault(x=>x.AccountId==targetId);
                if(p!=null){
                    string em = string.IsNullOrEmpty(p.Email) ? p.DisplayName : p.Email;
                    Clipboard.SetText(em);
                    ShowStatus(T("已复制邮箱：","Copied email: ")+em,StatusKind.Running,2500);
                }
            }catch(Exception){}
        };
        var upItem = new ToolStripMenuItem{Padding = new Padding(8,5,14,5)};
        upItem.Click += (s,e)=>MoveAccount(targetId,-1);
        var downItem = new ToolStripMenuItem{Padding = new Padding(8,5,14,5)};
        downItem.Click += (s,e)=>MoveAccount(targetId,1);
        var removeItem = new ToolStripMenuItem{Padding = new Padding(8,5,14,5),Tag = "danger"};
        removeItem.Click += (s,e)=>RemoveAccount(targetId);

        menu.Opening += (s,e)=>{
            menu.BackColor = CurrentTheme().CardBg;
            detailItem.Text = T("查看详细信息","View Details");
            aliasItem.Text = T("编辑备注…","Edit Alias…");
            copyItem.Text = T("复制邮箱","Copy Email");
            int idx = profiles.FindIndex(p=>p.AccountId==targetId);
            upItem.Text = T("上移","Move Up");
            upItem.Enabled = !switching&&!adding&&idx>0;
            downItem.Text = T("下移","Move Down");
            downItem.Enabled = !switching&&!adding&&idx>=0&&idx<profiles.Count-1;
            bool canRemove = !switching&&!adding&&cards.Count>1&&!card.IsActive;
            removeItem.Enabled = canRemove;
            removeItem.Text = card.IsActive
                ? T("当前使用中的账号不可删除","Active account cannot be deleted")
                : (cards.Count<=1 ? T("至少保留一个账号","At least one account required") : T("删除账号","Delete Account"));
        };
        menu.Items.Add(detailItem);
        menu.Items.Add(aliasItem);
        menu.Items.Add(copyItem);
        menu.Items.Add(new ToolStripSeparator());
        menu.Items.Add(upItem);
        menu.Items.Add(downItem);
        menu.Items.Add(new ToolStripSeparator());
        menu.Items.Add(removeItem);
        card.ContextMenuStrip = menu;
    }

    // ==================== App Menu (Import / Backup / Settings) ====================
    ContextMenuStrip BuildAppMenu(){
        var menu = new ContextMenuStrip{
            Renderer = modernMenuRenderer,
            ShowImageMargin = false,
            Font = new Font("Microsoft YaHei UI",9f),
            Padding = new Padding(2,4,2,4)
        };
        var importAuthItem = new ToolStripMenuItem{Padding = new Padding(8,5,14,5)};
        importAuthItem.Click += (s,e)=>ImportAuthJson();
        var exportBakItem = new ToolStripMenuItem{Padding = new Padding(8,5,14,5)};
        exportBakItem.Click += (s,e)=>ExportEncryptedBackup();
        var importBakItem = new ToolStripMenuItem{Padding = new Padding(8,5,14,5)};
        importBakItem.Click += (s,e)=>ImportEncryptedBackup();
        var trayToggleItem = new ToolStripMenuItem{Padding = new Padding(8,5,14,5)};
        trayToggleItem.Click += (s,e)=>{ settings.MinimizeToTray = !settings.MinimizeToTray; SaveSettings(); };
        var hideToTrayItem = new ToolStripMenuItem{Padding = new Padding(8,5,14,5)};
        hideToTrayItem.Click += (s,e)=>HideToTray();
        var exitItem = new ToolStripMenuItem{Padding = new Padding(8,5,14,5),Tag = "danger"};
        exitItem.Click += (s,e)=>ExitApplication();

        menu.Opening += (s,e)=>{
            menu.BackColor = CurrentTheme().CardBg;
            bool idle = !switching&&!adding;
            importAuthItem.Text = T("导入 auth.json…","Import auth.json…");
            importAuthItem.Enabled = idle;
            exportBakItem.Text = T("导出加密备份…","Export Encrypted Backup…");
            exportBakItem.Enabled = idle&&profiles.Count>0;
            importBakItem.Text = T("导入加密备份…","Import Encrypted Backup…");
            importBakItem.Enabled = idle;
            trayToggleItem.Text = (settings.MinimizeToTray ? "✓ " : "   ") + T("最小化时隐藏到托盘","Minimize to System Tray");
            hideToTrayItem.Text = T("立即隐藏到托盘","Hide to Tray Now");
            exitItem.Text = T("退出程序","Exit");
        };
        menu.Items.Add(importAuthItem);
        menu.Items.Add(exportBakItem);
        menu.Items.Add(importBakItem);
        menu.Items.Add(new ToolStripSeparator());
        menu.Items.Add(trayToggleItem);
        menu.Items.Add(hideToTrayItem);
        menu.Items.Add(new ToolStripSeparator());
        menu.Items.Add(exitItem);
        return menu;
    }

    // ==================== Import / Export Backup ====================
    void ImportAuthJson(){
        if(switching||adding) return;
        using(var ofd = new OpenFileDialog{
            Title = T("选择 auth.json 文件","Select auth.json File"),
            Filter = "JSON (*.json)|*.json|All Files (*.*)|*.*"
        }){
            if(ofd.ShowDialog(this)!=DialogResult.OK) return;
            try{
                byte[] bytes = File.ReadAllBytes(ofd.FileName);
                Account(bytes);
                bool inserted;
                lock(vaultLock){
                    var store = LoadOrInitStore();
                    inserted = store.Upsert(vault,bytes);
                }
                var prof = ReadProfile(bytes,T("新账号","Account"));
                ShowStatus((inserted ? T("已导入账号 ","Imported account ") : T("已更新账号 ","Updated account "))+prof.DisplayName,StatusKind.Running,4000);
                UpdateState();
                RefreshUsageAsync(false);
            }catch(Exception ex){
                ShowStatus(ex.Message,StatusKind.Error,5000);
            }
        }
    }

    void ExportEncryptedBackup(){
        if(switching||adding) return;
        using(var dlg = new InputDialog(
            T("导出加密备份","Export Encrypted Backup"),
            T("设置备份密码（AES-256 加密）：","Set backup passphrase (AES-256 encrypted):"),
            "",true,T("再次确认密码：","Confirm passphrase:"),true,dpiScale)){
            if(dlg.ShowDialog(this)!=DialogResult.OK) return;
            using(var sfd = new SaveFileDialog{
                Title = T("保存加密备份","Save Encrypted Backup"),
                FileName = "codex-accounts-"+DateTime.Now.ToString("yyyyMMdd")+".codexbak",
                Filter = "Codex Backup (*.codexbak)|*.codexbak|All Files (*.*)|*.*"
            }){
                if(sfd.ShowDialog(this)!=DialogResult.OK) return;
                try{
                    Accounts store;
                    lock(vaultLock) store = LoadOrInitStore();
                    if(store.Items.Count==0) throw new Exception(T("没有可导出的账号。","No accounts to export."));
                    var payload = new Dictionary<string,object>();
                    payload["accounts"] = store.Items.Select(Convert.ToBase64String).ToArray();
                    payload["aliases"] = settings.Aliases ?? new Dictionary<string,string>();
                    byte[] plain = Encoding.UTF8.GetBytes(new JavaScriptSerializer().Serialize(payload));
                    try{
                        byte[] encrypted = BackupCrypto.Encrypt(plain,dlg.Value1);
                        Atomic(sfd.FileName,encrypted);
                    }finally{ Array.Clear(plain,0,plain.Length); }
                    ShowStatus(T("已导出 "+store.Items.Count+" 个账号的加密备份","Exported encrypted backup ("+store.Items.Count+" accounts)"),StatusKind.Running,4000);
                }catch(Exception ex){
                    ShowStatus(ex.Message,StatusKind.Error,5000);
                }
            }
        }
    }

    void ImportEncryptedBackup(){
        if(switching||adding) return;
        using(var ofd = new OpenFileDialog{
            Title = T("选择加密备份文件","Select Encrypted Backup"),
            Filter = "Codex Backup (*.codexbak)|*.codexbak|All Files (*.*)|*.*"
        }){
            if(ofd.ShowDialog(this)!=DialogResult.OK) return;
            using(var dlg = new InputDialog(
                T("导入加密备份","Import Encrypted Backup"),
                T("请输入备份密码：","Enter backup passphrase:"),
                "",true,null,true,dpiScale)){
                if(dlg.ShowDialog(this)!=DialogResult.OK) return;
                try{
                    byte[] plain = BackupCrypto.Decrypt(File.ReadAllBytes(ofd.FileName),dlg.Value1);
                    int added = 0, updated = 0;
                    try{
                        var obj = new JavaScriptSerializer().Deserialize<Dictionary<string,object>>(Encoding.UTF8.GetString(plain));
                        var accList = obj!=null&&obj.ContainsKey("accounts") ? obj["accounts"] as object[] : null;
                        if(accList==null||accList.Length==0) throw new Exception(T("备份文件中没有账号数据。","No accounts found in backup."));
                        lock(vaultLock){
                            var store = LoadOrInitStore();
                            foreach(var itemObj in accList){
                                var b64 = itemObj as string;
                                if(string.IsNullOrEmpty(b64)) continue;
                                byte[] bytes = Convert.FromBase64String(b64);
                                Account(bytes);
                                if(store.Upsert(vault,bytes)) added++;
                                else updated++;
                            }
                        }
                        var al = GetDict(obj,"aliases");
                        if(al!=null){
                            foreach(var kv in al){
                                var v = kv.Value as string;
                                if(!string.IsNullOrEmpty(v)&&string.IsNullOrEmpty(GetAlias(kv.Key))){
                                    SetAlias(kv.Key,v);
                                }
                            }
                        }
                    }finally{ Array.Clear(plain,0,plain.Length); }
                    ShowStatus(T("备份导入完成：新增 "+added+" 个，更新 "+updated+" 个","Backup imported: "+added+" added, "+updated+" updated"),StatusKind.Running,4500);
                    UpdateState();
                    RefreshUsageAsync(false);
                }catch(Exception ex){
                    ShowStatus(ex.Message,StatusKind.Error,5000);
                }
            }
        }
    }

    // ==================== System Tray ====================
    ContextMenuStrip BuildTrayMenu(){
        var menu = new ContextMenuStrip{
            Renderer = modernMenuRenderer,
            ShowImageMargin = false,
            Font = new Font("Microsoft YaHei UI",9f),
            Padding = new Padding(2,4,2,4)
        };
        menu.Opening += (s,e)=>{
            menu.BackColor = CurrentTheme().CardBg;
            menu.Items.Clear();
            if(profiles.Count==0){
                var emptyItem = new ToolStripMenuItem(T("暂无已登记账号","No accounts yet")){Enabled = false,Padding = new Padding(8,5,14,5)};
                menu.Items.Add(emptyItem);
            }else{
                foreach(var p in profiles){
                    string id = p.AccountId;
                    bool isAct = (lastActiveId==id);
                    string label = LabelOf(id);
                    AccountUsage u;
                    string qText = "";
                    if(usageCache.TryGetValue(id,out u)&&u.Loaded&&u.ErrorKind==UsageErrorKind.None&&u.Primary!=null){
                        qText = "  (5h: "+u.Primary.RemainingPercent+"%)";
                    }
                    var item = new ToolStripMenuItem((isAct ? "● " : "   ") + label + qText){
                        Padding = new Padding(8,5,14,5),
                        Enabled = !switching&&!adding&&!isAct
                    };
                    item.Click += (sender,args)=>{ Choose(id); };
                    menu.Items.Add(item);
                }
            }
            menu.Items.Add(new ToolStripSeparator());
            var refItem = new ToolStripMenuItem(T("刷新额度","Refresh Quota")){Padding = new Padding(8,5,14,5),Enabled = !refreshingUsage&&!switching&&!adding};
            refItem.Click += (sender,args)=>RefreshUsageAsync(false);
            var showItem = new ToolStripMenuItem(T("显示主窗口","Show Window")){Padding = new Padding(8,5,14,5)};
            showItem.Click += (sender,args)=>RestoreFromTray();
            var exitItem = new ToolStripMenuItem(T("退出程序","Exit")){Padding = new Padding(8,5,14,5),Tag = "danger"};
            exitItem.Click += (sender,args)=>ExitApplication();
            menu.Items.Add(refItem);
            menu.Items.Add(showItem);
            menu.Items.Add(exitItem);
        };
        return menu;
    }

    void HideToTray(){
        Hide();
        if(!trayHintShown){
            trayHintShown = true;
            try{
                trayIcon.ShowBalloonTip(2000,T("Codex 账号切换","Codex Account Switcher"),
                    T("已最小化到系统托盘，右键托盘图标可快速切换账号。","Minimized to system tray. Right-click tray icon to quick-switch."),ToolTipIcon.Info);
            }catch(Exception){}
        }
    }
    void RestoreFromTray(){
        if(IsDisposed||Disposing) return;
        if(InvokeRequired){ BeginInvoke((Action)RestoreFromTray); return; }
        Show();
        if(WindowState==FormWindowState.Minimized) WindowState = FormWindowState.Normal;
        Activate();
        try{ SetForegroundWindow(Handle); }catch(Exception){}
        UpdateState();
    }
    void ExitApplication(){
        if(switching||adding){
            RestoreFromTray();
            if(waiting!=null) waiting.Cancel();
            if(addingCts!=null) addingCts.Cancel();
            return;
        }
        exiting = true;
        Close();
    }

    // ==================== Async Workflows ====================
    void ApplySnapshot(AccountSnapshot snap){
        if(IsDisposed||Disposing) return;
        if(InvokeRequired){ BeginInvoke((Action)(()=>ApplySnapshot(snap))); return; }
        if(snap.Profiles!=null) profiles = snap.Profiles;
        SyncCardsLayout(profiles,snap.ActiveId,snap.IsRunning);
        if(Environment.TickCount >= statusHoldUntil){
            status.SetState(snap.Message,snap.Kind);
        }
    }

    async void RefreshUsageAsync(bool silent){
        if(refreshingUsage||IsDisposed||Disposing) return;
        refreshingUsage = true;
        if(!silent){
            refreshBtn.Enabled = false;
            refreshBtn.Text = T("刷新中…","Loading…");
            foreach(var card in cards){
                if(card.Usage==null) card.Usage = new AccountUsage{Loading = true};
                else card.Usage.Loading = true;
                card.Invalidate();
            }
        }
        try{
            var map = await Task.Run(()=>{
                Accounts store;
                lock(vaultLock) store = LoadOrInitStore();
                if(store.Items.Count==0) return new Dictionary<string,AccountUsage>(StringComparer.Ordinal);
                byte[] live = File.Exists(auth) ? File.ReadAllBytes(auth) : null;
                string liveId = null;
                if(live!=null){ try{ liveId = Account(live); }catch(Exception){} }
                var entries = new List<KeyValuePair<string,byte[]>>();
                foreach(var item in store.Items){
                    string id = Account(item);
                    byte[] bytes = (liveId!=null&&id==liveId) ? live : item;
                    entries.Add(new KeyValuePair<string,byte[]>(id,bytes));
                }
                var tasks = entries.Select(kv=>Task.Run(()=>new KeyValuePair<string,AccountUsage>(kv.Key,FetchUsage(kv.Value)))).ToArray();
                Task.WaitAll(tasks);
                var dict = new Dictionary<string,AccountUsage>(StringComparer.Ordinal);
                foreach(var t in tasks) dict[t.Result.Key] = t.Result.Value;
                return dict;
            });
            if(!IsDisposed&&!Disposing){
                foreach(var kv in map) usageCache[kv.Key] = kv.Value;
                foreach(var card in cards){
                    AccountUsage u;
                    if(usageCache.TryGetValue(card.AccountId,out u)){
                        card.Usage = u;
                        card.Invalidate();
                    }
                }
            }
        }catch(Exception ex){
            if(!IsDisposed&&!Disposing&&!silent){
                foreach(var card in cards){
                    card.Usage = new AccountUsage{Loaded = true,ErrorKind = UsageErrorKind.Custom,CustomError = ex.Message};
                    card.Invalidate();
                }
            }
        }finally{
            refreshingUsage = false;
            if(!IsDisposed&&!Disposing){
                refreshBtn.Text = T("刷新额度","Refresh");
                refreshBtn.Enabled = !switching&&!adding;
            }
        }
    }

    async void AddAccountAsync(){
        if(adding){
            if(addingCts!=null) addingCts.Cancel();
            return;
        }
        if(switching) return;
        adding = true;
        generation++;
        poll.Stop();
        addingCts = new CancellationTokenSource();
        addBtn.Text = T("取消添加","Cancel");
        addBtn.IsDanger = true;
        addBtn.Invalidate();
        refreshBtn.Enabled = false;
        langBtn.Enabled = false;
        foreach(var c in cards){ c.Enabled = false; c.Invalidate(); }
        ShowStatus(T("正在打开浏览器，请完成新账号的 ChatGPT 登录…","Opening browser for ChatGPT sign-in…"),StatusKind.Working);
        bool hadError = false;
        string doneMsg = null;
        try{
            var token = addingCts.Token;
            var res = await Task.Run(()=>{
                var hosts = Inspect();
                var app = FindApp(hosts);
                string codexExe = Path.Combine(Path.GetDirectoryName(app),"resources","codex.exe");
                if(!File.Exists(codexExe)) throw new Exception(T("找不到 Codex 登录组件，请确认已安装 Codex。","Codex CLI not found. Please ensure Codex is installed."));
                string tempHome = Path.Combine(Path.GetTempPath(),"codex-add-"+Guid.NewGuid().ToString("N"));
                Directory.CreateDirectory(tempHome);
                try{
                    var psi = new ProcessStartInfo(codexExe,"login -c cli_auth_credentials_store=\"file\""){
                        UseShellExecute = false,
                        CreateNoWindow = true,
                        RedirectStandardOutput = true,
                        RedirectStandardError = true,
                        WorkingDirectory = Path.GetDirectoryName(app)
                    };
                    foreach(var key in psi.EnvironmentVariables.Keys.Cast<string>().ToArray()){
                        if(key.StartsWith("CODEX_",StringComparison.OrdinalIgnoreCase)||key.StartsWith("OPENAI_",StringComparison.OrdinalIgnoreCase))
                            psi.EnvironmentVariables.Remove(key);
                    }
                    psi.EnvironmentVariables["CODEX_HOME"] = tempHome;
                    using(var proc = Process.Start(psi)){
                        proc.BeginOutputReadLine();
                        proc.BeginErrorReadLine();
                        using(token.Register(()=>{ try{ if(!proc.HasExited) proc.Kill(); }catch(Exception){} })){
                            if(!proc.WaitForExit(180000)){
                                try{ if(!proc.HasExited) proc.Kill(); }catch(Exception){}
                                throw new Exception(T("登录超时（3 分钟），请重试。","Sign-in timed out (3 min). Please try again."));
                            }
                        }
                        token.ThrowIfCancellationRequested();
                        if(proc.ExitCode!=0) throw new Exception(T("登录未完成或已取消。","Sign-in was cancelled or failed."));
                    }
                    string newAuthFile = Path.Combine(tempHome,"auth.json");
                    if(!File.Exists(newAuthFile)) throw new Exception(T("未获取到登录凭据，请重试。","No credentials received. Please try again."));
                    byte[] newBytes = File.ReadAllBytes(newAuthFile);
                    Account(newBytes);
                    bool inserted;
                    lock(vaultLock){
                        var store = LoadOrInitStore();
                        inserted = store.Upsert(vault,newBytes);
                    }
                    var prof = ReadProfile(newBytes,T("新账号","New Account"));
                    return new KeyValuePair<bool,AccountProfile>(inserted,prof);
                }finally{
                    try{ if(Directory.Exists(tempHome)) ClearDir(tempHome); }catch(Exception){}
                }
            },token);
            doneMsg = (res.Key ? T("已添加账号 ","Added account ") : T("已更新账号 ","Updated account "))+res.Value.DisplayName;
        }catch(OperationCanceledException){
            hadError = true;
            ShowStatus(T("已取消添加账号。","Add account cancelled."),StatusKind.Idle,4000);
        }catch(Exception ex){
            hadError = true;
            ShowStatus(ex.Message,StatusKind.Error,5000);
        }finally{
            adding = false;
            if(addingCts!=null){ addingCts.Dispose(); addingCts = null; }
            if(!IsDisposed&&!Disposing){
                addBtn.Text = T("+ 添加账号","+ Add");
                addBtn.IsDanger = false;
                addBtn.Invalidate();
                refreshBtn.Enabled = !refreshingUsage;
                langBtn.Enabled = true;
                foreach(var c in cards){ c.Enabled = true; c.Invalidate(); }
                if(!hadError){
                    if(!string.IsNullOrEmpty(doneMsg)) ShowStatus(doneMsg,StatusKind.Running,4000);
                    UpdateState();
                    RefreshUsageAsync(false);
                }
                poll.Interval = 1800;
                poll.Start();
            }
        }
    }

    async void UpdateState(){
        if(switching||adding||checking||IsDisposed) return;
        int stamp = generation;
        checking = true;
        try{
            var snap = await Task.Run(()=>InspectSnapshot(Inspect()));
            if(stamp==generation&&!switching&&!adding) ApplySnapshot(snap);
        }catch(Exception ex){
            if(stamp==generation&&!switching&&!adding) ShowStatus(ex.Message,StatusKind.Error);
        }finally{ checking = false; }
    }

    void Waiting(string targetId,string message){
        if(IsDisposed||Disposing) return;
        if(InvokeRequired){ BeginInvoke((Action)(()=>Waiting(targetId,message))); return; }
        if(!switching||waiting==null||waiting.IsCancellationRequested) return;
        pending = targetId;
        foreach(var card in cards){
            bool isTarget = (card.AccountId==targetId);
            card.IsCancelable = isTarget;
            card.Enabled = isTarget;
            card.Invalidate();
        }
        ShowStatus(message,StatusKind.Working);
    }

    void SwitchTo(string targetId,CancellationToken token){
        var hosts = Inspect();
        var app = FindApp(hosts);
        Accounts store;
        lock(vaultLock) store = LoadOrInitStore();
        profiles = ReadAllProfiles(store);
        string currentId = null;
        if(File.Exists(auth)){
            try{ currentId = Account(File.ReadAllBytes(auth)); }catch(Exception){}
        }
        var spec = LaunchInfo(app);
        if(hosts.Count==1&&currentId==targetId){
            ApplySnapshot(InspectSnapshot(hosts));
            return;
        }
        if(!File.Exists(app)) throw new Exception(T("找不到 Codex。","Codex executable not found."));
        ExitProfiles(hosts,targetId,token);
        token.ThrowIfCancellationRequested();
        if(Inspect().Count!=0) throw new Exception(T("Codex 仍在运行，请稍后再试。","Codex is still running. Please retry shortly."));
        ShowStatus(T("正在切换到 ","Switching to ")+LabelOf(targetId)+"…",StatusKind.Working);
        if(File.Exists(auth)){
            try{ currentId = Account(File.ReadAllBytes(auth)); }catch(Exception){}
        }
        lock(vaultLock) store.SelectById(vault,auth,targetId);
        try{
            VerifyLogin(app,LabelOf(targetId));
            if(Inspect().Count!=0) throw new Exception(T("检测到新的窗口，请退出后重试。","Another Codex window was detected. Please close it first."));
            Process.Start(spec);
        }catch{
            if(Inspect().Count==0&&currentId!=null&&currentId!=targetId){
                lock(vaultLock) store.SelectById(vault,auth,currentId);
            }
            throw;
        }
        for(int i=0;i<30;i++){
            Thread.Sleep(650);
            var active = Inspect();
            if(active.Count==1&&active[0].Process.MainWindowHandle!=IntPtr.Zero){
                ApplySnapshot(InspectSnapshot(active));
                return;
            }
        }
        ShowStatus(T("请查看 Codex 启动状态。","Please check Codex launch status."),StatusKind.Working,4000);
    }

    async void Choose(string targetId){
        if(adding) return;
        if(switching){
            if(pending==targetId&&waiting!=null) waiting.Cancel();
            return;
        }
        switching = true;
        generation++;
        poll.Stop();
        waiting = new CancellationTokenSource();
        addBtn.Enabled = false;
        refreshBtn.Enabled = false;
        langBtn.Enabled = false;
        foreach(var card in cards){
            card.IsBusy = true;
            card.IsCancelable = false;
            card.Enabled = false;
            card.Invalidate();
        }
        ShowStatus(T("正在准备切换到 ","Preparing switch to ")+LabelOf(targetId)+"…",StatusKind.Working);
        bool hadError = false;
        try{
            await Task.Run(()=>SwitchTo(targetId,waiting.Token));
        }catch(OperationCanceledException){
            hadError = true;
            ShowStatus(T("已取消切换。","Switch cancelled."),StatusKind.Idle,4000);
        }catch(Exception e){
            hadError = true;
            ShowStatus(e.Message,StatusKind.Error,6000);
        }finally{
            pending = null;
            switching = false;
            foreach(var card in cards){
                card.IsBusy = false;
                card.IsCancelable = false;
                card.Enabled = true;
                card.Invalidate();
            }
            waiting.Dispose(); waiting = null;
            if(!IsDisposed&&!Disposing){
                addBtn.Enabled = true;
                refreshBtn.Enabled = !refreshingUsage;
                langBtn.Enabled = true;
                if(!hadError){
                    UpdateState();
                    RefreshUsageAsync(true);
                }
                poll.Interval = 1800;
                poll.Start();
            }
        }
    }

    void StartShowWatcher(){
        try{
            bool created;
            showSignal = new EventWaitHandle(false,EventResetMode.AutoReset,ShowEventName,out created);
            var thread = new Thread(()=>{
                while(!stopWatcher){
                    try{
                        if(showSignal.WaitOne(500)&&!stopWatcher) RestoreFromTray();
                    }catch(Exception){ break; }
                }
            }){IsBackground = true};
            thread.Start();
        }catch(Exception){}
    }

    void OnSystemPreferenceChanged(object sender,UserPreferenceChangedEventArgs e){
        if(settings.Theme=="system"&&!IsDisposed&&!Disposing){
            try{ BeginInvoke((Action)ApplyThemeAndLanguage); }catch(Exception){}
        }
    }

    AccountPanel(){
        using(var g = CreateGraphics()) dpiScale = g.DpiX/96f;
        Font = new Font("Microsoft YaHei UI",9.5f);
        StartPosition = FormStartPosition.CenterScreen;
        AutoScaleMode = AutoScaleMode.None;
        ClientSize = new Size(Sx(560,dpiScale),Sx(410,dpiScale));
        FormBorderStyle = FormBorderStyle.FixedSingle;
        MaximizeBox = false;
        DoubleBuffered = true;
        Icon appIcon = null;
        try{ appIcon = CreateAppIcon(); Icon = appIcon; }catch(Exception){}

        // Row 1: Top Action Toolbar (x=20..540, y=14, h=34)
        var btnFont = new Font("Microsoft YaHei UI",8.5f);
        var boldBtnFont = new Font("Microsoft YaHei UI",8.25f,FontStyle.Bold);

        addBtn.Bounds = new Rectangle(Sx(20,dpiScale),Sx(14,dpiScale),Sx(96,dpiScale),Sx(34,dpiScale));
        addBtn.Font = boldBtnFont;
        addBtn.Click += (s,e)=>AddAccountAsync();
        Controls.Add(addBtn);

        refreshBtn.Bounds = new Rectangle(Sx(124,dpiScale),Sx(14,dpiScale),Sx(84,dpiScale),Sx(34,dpiScale));
        refreshBtn.Font = btnFont;
        refreshBtn.Click += (s,e)=>RefreshUsageAsync(false);
        Controls.Add(refreshBtn);

        pinBtn.Bounds = new Rectangle(Sx(344,dpiScale),Sx(14,dpiScale),Sx(48,dpiScale),Sx(34,dpiScale));
        pinBtn.Font = btnFont;
        pinBtn.Click += (s,e)=>TogglePin();
        Controls.Add(pinBtn);

        themeBtn.Bounds = new Rectangle(Sx(398,dpiScale),Sx(14,dpiScale),Sx(48,dpiScale),Sx(34,dpiScale));
        themeBtn.Font = btnFont;
        themeBtn.Click += (s,e)=>CycleTheme();
        Controls.Add(themeBtn);

        langBtn.Bounds = new Rectangle(Sx(452,dpiScale),Sx(14,dpiScale),Sx(44,dpiScale),Sx(34,dpiScale));
        langBtn.Font = boldBtnFont;
        langBtn.Click += (s,e)=>ToggleLanguage();
        Controls.Add(langBtn);

        appMenu = BuildAppMenu();
        menuBtn.Bounds = new Rectangle(Sx(502,dpiScale),Sx(14,dpiScale),Sx(38,dpiScale),Sx(34,dpiScale));
        menuBtn.Font = boldBtnFont;
        menuBtn.Click += (s,e)=>appMenu.Show(menuBtn,new Point(menuBtn.Width,menuBtn.Height+4),ToolStripDropDownDirection.BelowLeft);
        Controls.Add(menuBtn);

        // Row 2: Full-width Status Banner (x=20..540, y=56, h=44)
        status.Bounds = new Rectangle(Sx(20,dpiScale),Sx(56,dpiScale),Sx(520,dpiScale),Sx(44,dpiScale));
        status.Font = new Font("Microsoft YaHei UI",8.75f);
        status.SetState(T("正在检查账号状态…","Checking account status…"),StatusKind.Working);
        Controls.Add(status);

        // Row 3: Scrollable Account Cards
        cardHost.Bounds = new Rectangle(Sx(20,dpiScale),Sx(112,dpiScale),Sx(520,dpiScale),Sx(280,dpiScale));
        cardHost.AutoScroll = false;
        Controls.Add(cardHost);

        // System Tray
        trayMenu = BuildTrayMenu();
        trayIcon.Icon = appIcon ?? SystemIcons.Application;
        trayIcon.ContextMenuStrip = trayMenu;
        trayIcon.Visible = true;
        trayIcon.DoubleClick += (s,e)=>RestoreFromTray();

        ApplyThemeAndLanguage();
        StartShowWatcher();
        SystemEvents.UserPreferenceChanged += OnSystemPreferenceChanged;

        poll.Tick += (s,e)=>{ poll.Interval = 1800; UpdateState(); };
        quotaTimer.Tick += (s,e)=>{ if(!switching&&!adding) RefreshUsageAsync(true); };

        HandleCreated += (s,e)=>ApplyTitleBarTheme(this,CurrentTheme().IsDark);
        Shown += (s,e)=>{ ActiveControl = null; UpdateState(); RefreshUsageAsync(false); poll.Start(); quotaTimer.Start(); };
        Activated += (s,e)=>UpdateState();
        Resize += (s,e)=>{ if(WindowState==FormWindowState.Minimized&&settings.MinimizeToTray) HideToTray(); };
        FormClosing += (s,e)=>{
            if((switching||adding)&&e.CloseReason==CloseReason.UserClosing){
                if(waiting!=null) waiting.Cancel();
                if(addingCts!=null) addingCts.Cancel();
                e.Cancel = true;
                return;
            }
            if(!exiting&&e.CloseReason==CloseReason.UserClosing){
                exiting = true;
            }
        };
        FormClosed += (s,e)=>{
            stopWatcher = true;
            SystemEvents.UserPreferenceChanged -= OnSystemPreferenceChanged;
            if(showSignal!=null){ try{ showSignal.Set(); showSignal.Dispose(); }catch(Exception){} }
            poll.Dispose();
            quotaTimer.Dispose();
            trayIcon.Visible = false;
            trayIcon.Dispose();
            trayMenu.Dispose();
            appMenu.Dispose();
            DisposeCards();
            tip.Dispose();
        };
    }

    static void ClearDir(string path){
        var dir = new DirectoryInfo(path);
        if(!dir.Exists) return;
        if((dir.Attributes&FileAttributes.ReparsePoint)!=0){ dir.Delete(); return; }
        foreach(var child in dir.GetDirectories()) ClearDir(child.FullName);
        foreach(var f in dir.GetFiles()){
            if((f.Attributes&FileAttributes.ReparsePoint)==0&&f.IsReadOnly) f.IsReadOnly = false;
            f.Delete();
        }
        dir.Delete();
    }

    // ==================== CLI Self-Test ====================
    static void Check(){
        var store = LoadOrInitStore();
        Console.WriteLine(InspectSnapshot(Inspect()).Message);
        var file = Path.Combine(Path.GetTempPath(),Guid.NewGuid().ToString("N")+".test");
        try{
            var first = Encoding.UTF8.GetBytes(@"{""auth_mode"":""chatgpt"",""tokens"":{""access_token"":""test"",""account_id"":""one""}}");
            var other = Encoding.UTF8.GetBytes(Encoding.UTF8.GetString(first).Replace("one","two"));
            var third = Encoding.UTF8.GetBytes(Encoding.UTF8.GetString(first).Replace("one","three"));
            var updated = Encoding.UTF8.GetBytes(Encoding.UTF8.GetString(first).Replace("test","renewed"));
            var test = new Accounts{Items = new List<byte[]>{first,other}};
            File.WriteAllBytes(file,updated);
            test.SelectById(file+".protected",file,"two");
            if(!File.ReadAllBytes(file).SequenceEqual(other)) throw new Exception("Switch to two failed");
            var loaded = Accounts.Load(file+".protected");
            if(!loaded.Upsert(file+".protected",third)) throw new Exception("Add third failed");
            if(!loaded.MoveById(file+".protected","three",-1)) throw new Exception("Reorder move up failed");
            if(Accounts.Load(file+".protected").FindIndexById("three")!=1) throw new Exception("Reorder verify failed");
            loaded.SelectById(file+".protected",file,"three");
            if(!File.ReadAllBytes(file).SequenceEqual(third)) throw new Exception("Switch to three failed");
            Accounts.Load(file+".protected").SelectById(file+".protected",file,"one");
            if(!File.ReadAllBytes(file).SequenceEqual(updated)) throw new Exception("Switch back to one failed");

            // Encrypted backup round-trip + wrong passphrase rejection
            byte[] bakPlain = Encoding.UTF8.GetBytes("{\"ok\":true}");
            byte[] bakEnc = BackupCrypto.Encrypt(bakPlain,"pass123!");
            byte[] bakDec = BackupCrypto.Decrypt(bakEnc,"pass123!");
            if(!bakDec.SequenceEqual(bakPlain)) throw new Exception("Backup decrypt mismatch");
            bool rejected = false;
            try{ BackupCrypto.Decrypt(bakEnc,"wrong"); }catch(Exception){ rejected = true; }
            if(!rejected) throw new Exception("Backup wrong passphrase was not rejected");

            if(LaunchInfo(FindApp(Inspect())).EnvironmentVariables["CODEX_HOME"]!=homeA) throw new Exception("CODEX_HOME mismatch");
            Console.WriteLine("Multi-account OK. Reorder OK. DPAPI OK. Backup Crypto OK. Default home OK.");
        }finally{
            if(File.Exists(file)) File.Delete(file);
            if(File.Exists(file+".protected")) File.Delete(file+".protected");
        }
    }

    [STAThread]
    static int Main(string[] args){
        try{
            try{ ServicePointManager.SecurityProtocol |= (SecurityProtocolType)3072; }catch(Exception){}
            if(args.Length==1&&args[0]=="check"){ Check(); return 0; }
            bool acquired;
            using(var mutex = new Mutex(true,@"LocalCodexAccountPanelOnly",out acquired)){
                if(!acquired){
                    try{
                        using(var ev = EventWaitHandle.OpenExisting(ShowEventName)) ev.Set();
                    }catch(Exception){
                        MessageBox.Show(T("切换器已打开。","Codex Account Switcher is already running."),T("Codex 账号切换","Codex Account Switcher"));
                    }
                    return 0;
                }
                try{ SetProcessDPIAware(); }catch(Exception){}
                Application.EnableVisualStyles();
                Application.SetCompatibleTextRenderingDefault(false);
                Application.Run(new AccountPanel());
            }
            return 0;
        }catch(Exception e){
            if(args.Length==1&&args[0]=="check") Console.WriteLine(e.Message);
            else MessageBox.Show(e.Message,T("Codex 账号切换","Codex Account Switcher"));
            return 1;
        }
    }
}
