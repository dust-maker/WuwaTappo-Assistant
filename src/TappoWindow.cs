using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.IO;
using System.Text;
using System.Text.RegularExpressions;
using System.Runtime.InteropServices;
using System.Windows.Automation;
using Rect = System.Windows.Rect;

namespace TappoChest
{
    // Only use the desktop pet document to open chests. No screen-coordinate clicks.
    internal sealed class TappoWindow
    {
        // An empty setting means automatic discovery. A manual selection can
        // restrict the match, but it can never start or authorize an arbitrary exe.
        internal static volatile string PreferredPath = "";
        internal static string PetPath { get { string reason; return FindPetPath(out reason); } }
        const string PetFileName = "WuwaTappo.exe";
        const string WindowClass = "Tauri Window";
        const string WindowName = "Wuwa Tappo";
        const string RenderClass = "Chrome_RenderWidgetHostHWND";
        delegate bool EnumProc(IntPtr h, IntPtr data);
        [DllImport("user32.dll", CharSet = CharSet.Unicode)]
        static extern int GetWindowText(IntPtr h, StringBuilder text, int count);
        [DllImport("user32.dll", CharSet = CharSet.Unicode)]
        static extern int GetClassName(IntPtr h, StringBuilder builder, int count);
        [DllImport("user32.dll")] static extern bool EnumWindows(EnumProc callback, IntPtr data);
        [DllImport("user32.dll")] static extern uint GetWindowThreadProcessId(IntPtr h, out uint pid);
        [DllImport("user32.dll")] static extern bool EnumChildWindows(IntPtr h, EnumProc callback, IntPtr data);
        [DllImport("user32.dll")] static extern bool IsWindowVisible(IntPtr h);
        [DllImport("user32.dll")] static extern bool IsIconic(IntPtr h);
        [DllImport("user32.dll")] static extern bool IsChild(IntPtr parent, IntPtr child);
        [DllImport("user32.dll")] static extern int GetWindowRgnBox(IntPtr h, out System.Drawing.Rectangle box);
        [DllImport("user32.dll")] static extern IntPtr GetWindow(IntPtr h, uint cmd);
        [DllImport("kernel32.dll")] static extern IntPtr OpenProcess(uint access, bool inherit, uint pid);
        [DllImport("kernel32.dll", CharSet = CharSet.Unicode, SetLastError = true)]
        static extern bool QueryFullProcessImageName(IntPtr handle, int options, StringBuilder path, ref int len);
        [DllImport("kernel32.dll")] static extern bool CloseHandle(IntPtr handle);
        [DllImport("kernel32.dll", CharSet = CharSet.Unicode)]
        static extern uint GetDriveType(string root);

        static List<IntPtr> TopWindows(string cls, string title, IntPtr owner)
        {
            var found = new List<IntPtr>();
            var name = new StringBuilder(128);
            // Leave an extra character to reject a longer title with the same prefix.
            var caption = new StringBuilder(title.Length + 2);
            bool ok = EnumWindows(delegate(IntPtr h, IntPtr data) {
                if (GetClassName(h, name, name.Capacity) == 0 || name.ToString() != cls) return true;
                if (owner != IntPtr.Zero && GetWindow(h, 4) != owner) return true; // GW_OWNER
                if (GetWindowText(h, caption, caption.Capacity) == title.Length && caption.ToString() == title)
                    found.Add(h);
                return true;
            }, IntPtr.Zero);
            if (!ok) found.Clear();
            return found;
        }

        static string ImagePath(uint pid)
        {
            IntPtr p = OpenProcess(0x1000, false, pid); // PROCESS_QUERY_LIMITED_INFORMATION
            if (p == IntPtr.Zero) return "";
            try
            {
                int n = 32768;
                StringBuilder sb = new StringBuilder(n);
                return QueryFullProcessImageName(p, 0, sb, ref n) ? sb.ToString() : "";
            }
            finally { CloseHandle(p); }
        }

        static string NormalizePetPath(string path)
        {
            if (String.IsNullOrWhiteSpace(path) || !Regex.IsMatch(path, @"^[A-Za-z]:[\\/]")) return "";
            try
            {
                if (!String.Equals(Path.GetFileName(path), PetFileName, StringComparison.OrdinalIgnoreCase)) return "";
                return Path.GetFullPath(path);
            }
            catch (ArgumentException) { return ""; }
            catch (NotSupportedException) { return ""; }
            catch (IOException) { return ""; }
        }

        // Product strings are compatibility checks, not a digital signature.
        internal static string CheckCandidate(int windows, string image, string product, string company, string preferred)
        {
            if (windows == 0) return "等待 Wuwa Tappo 启动";
            if (windows != 1) return "发现多个桌宠窗口，请只保留一个";
            if (String.IsNullOrEmpty(image)) return "无法读取桌宠路径，请检查权限";
            string actual = NormalizePetPath(image);
            if (actual.Length == 0) return "窗口不属于本机的 WuwaTappo.exe";
            if (!String.Equals(product, WindowName, StringComparison.OrdinalIgnoreCase) ||
                !String.Equals(company, "kuro", StringComparison.OrdinalIgnoreCase))
                return "桌宠版本信息不匹配，已暂停识别";
            if (!String.IsNullOrEmpty(preferred))
            {
                string selected = NormalizePetPath(preferred);
                if (selected.Length == 0) return "请指定本机 WuwaTappo.exe 的完整路径";
                if (!String.Equals(selected, actual, StringComparison.OrdinalIgnoreCase))
                    return "当前桌宠与指定路径不符，请重新选择或改用自动识别";
            }
            return "";
        }

        static string Resolve(out IntPtr main, out string reason)
        {
            main = IntPtr.Zero;
            var matches = TopWindows(WindowClass, WindowName, IntPtr.Zero);
            if (matches.Count != 1)
            {
                reason = CheckCandidate(matches.Count, null, null, null, null);
                return "";
            }
            IntPtr candidate = matches[0];
            uint pid, current;
            string image = GetWindowThreadProcessId(candidate, out pid) != 0 ? ImagePath(pid) : "";
            // Only inspect version resources in the actual running image. Do
            // not touch a user-supplied path or follow a network location.
            if (NormalizePetPath(image).Length == 0)
            {
                reason = CheckCandidate(1, image, null, null, null);
                return "";
            }
            uint drive = GetDriveType(Path.GetPathRoot(image));
            if (drive != 2 && drive != 3 && drive != 6) // removable, fixed or RAM drive
            {
                reason = "仅支持安装在本机磁盘的桌宠";
                return "";
            }
            try
            {
                var version = FileVersionInfo.GetVersionInfo(image);
                reason = CheckCandidate(1, image, version.ProductName, version.CompanyName, PreferredPath);
                if (reason.Length != 0) return "";
            }
            catch (Exception)
            {
                reason = "无法核对桌宠版本信息，请检查安装和权限";
                return "";
            }
            if (GetWindowThreadProcessId(candidate, out current) == 0 || current != pid)
            {
                reason = "桌宠已重新启动，正在重新识别";
                return "";
            }
            main = candidate;
            return image;
        }

        internal static string FindPetPath(out string reason)
        {
            IntPtr main;
            return Resolve(out main, out reason);
        }

        internal static bool IsExpectedProcess(IntPtr h)
        {
            IntPtr main;
            string reason;
            return h != IntPtr.Zero && Resolve(out main, out reason).Length != 0 && main == h;
        }

        internal static int PetVisibility(IntPtr main)
        {
            if (!IsExpectedProcess(main)) return -1;
            var inputs = TopWindows("DesktopCatInput", "DesktopCatInput", main);
            if (inputs.Count != 1) return -1;
            IntPtr input = inputs[0];
            uint a, b;
            if (GetWindowThreadProcessId(input, out a) == 0 || GetWindowThreadProcessId(main, out b) == 0 || a != b) return -1;
            System.Drawing.Rectangle region;
            int kind = GetWindowRgnBox(main, out region);
            if (kind == 1 && !IsWindowVisible(input)) return 0;
            if (kind >= 2 && IsWindowVisible(input)) return 1;
            return -1;
        }

        internal static IntPtr FindDocumentWindow(IntPtr h, bool includeHidden = false)
        {
            IntPtr found = IntPtr.Zero;
            int count = 0;
            EnumChildWindows(h, delegate(IntPtr ch, IntPtr data) {
                StringBuilder text = new StringBuilder(100);
                if ((includeHidden || IsWindowVisible(ch)) && GetClassName(ch, text, 100) > 0 && text.ToString() == RenderClass)
                {
                    found = ch;
                    count++;
                }
                return true;
            }, IntPtr.Zero);
            return count == 1 ? found : IntPtr.Zero;
        }

        static bool Live(IntPtr main, IntPtr web)
        {
            return main != IntPtr.Zero && web != IntPtr.Zero &&
                IsWindowVisible(main)
                && !IsIconic(main) && IsExpectedProcess(main) && IsChild(main, web)
                && IsWindowVisible(web) && web == FindDocumentWindow(main);
        }

        internal static bool Token(string classList, string css)
        {
            return (" " + (classList ?? "") + " ").IndexOf(" " + css + " ", StringComparison.Ordinal) >= 0;
        }

        internal static int ReadCount(string text)
        {
            text = (text ?? "").Trim().TrimEnd('+');
            if (!Regex.IsMatch(text, @"^(?:[0-9]{1,9}|[0-9]{1,3}(?:,[0-9]{3}){1,2})$")) return -1;
            int n;
            return int.TryParse(text.Replace(",", ""), out n) ? n : -1;
        }

        static bool Visible(AutomationElement.AutomationElementInformation info)
        {
            return !info.IsOffscreen && !info.BoundingRectangle.IsEmpty &&
                info.BoundingRectangle.Width > 1 && info.BoundingRectangle.Height > 1;
        }

        static bool NearPet(Rect a, Rect pet)
        {
            if (pet.IsEmpty || pet.Width < 25 || pet.Height < 25 || a.IsEmpty) return false;
            double unit = Math.Max(pet.Height, pet.Width);
            double dx = Math.Abs(a.X + a.Width / 2 - pet.X - pet.Width / 2);
            double dy = Math.Abs(a.Y + a.Height / 2 - pet.Y - pet.Height / 2);
            return dx < unit * 1.4 && dy < unit * 1.25 && a.Width < unit && a.Height < unit;
        }

        internal static bool ReadyClass(string cls, string name, bool button, bool enabled, bool visible)
        {
            if (!button || !enabled || !visible || string.IsNullOrWhiteSpace(cls)) return false;
            if (Regex.IsMatch(name ?? "", @"\d+\s*[:：]\s*\d+|倒计时|冷却|未就绪|不足|剩余|locked|cooldown", RegexOptions.IgnoreCase)) return false;
            if (Regex.IsMatch(cls, "cooldown|disabled|empty|timer|countdown|locked|opening|pending|loading|unavailable|--open|--press", RegexOptions.IgnoreCase)) return false;
            return Token(cls, "chest-btn") || Token(cls, "reward-btn");
        }

        static bool Button(AutomationElement.AutomationElementInformation info)
        {
            return info.ControlType==ControlType.Button || (Token(info.ClassName,"reward-btn") &&
                (info.ControlType==ControlType.Group || info.ControlType==ControlType.Image ||
                 info.ControlType==ControlType.Hyperlink || info.ControlType==ControlType.Custom));
        }

        static string Side(Rect r, Rect pet)
        {
            double x = (r.X + r.Width / 2 - pet.X) / pet.Width;
            double y = (r.Y + r.Height / 2 - pet.Y) / pet.Height;
            if (y < 0.15 || y > 0.95) return x < 0.5 ? "左" : "右";
            return (x > 0.5 ? "右" : "左") + (y < 0.62 ? "上" : "下");
        }

        internal Frame Read()
        {
            IntPtr main;
            string reason;
            if (Resolve(out main, out reason).Length == 0) return Frame.Wait(reason);
            if (IsIconic(main) || !IsWindowVisible(main)) return Frame.Wait("等待桌宠显示");
            IntPtr web = FindDocumentWindow(main);
            if (web == IntPtr.Zero) return Frame.Wait("等待桌宠界面加载");
            AutomationElement root = AutomationElement.FromHandle(web);
            if (root == null) return Frame.Wait("等待桌宠文档加载");

            // A single cache request keeps idle polling inexpensive, even with WebView2.
            AutomationElementCollection nodes;
            {
                CacheRequest cache = new CacheRequest();
                cache.TreeScope = TreeScope.Element;
                cache.Add(AutomationElement.ClassNameProperty);
                cache.Add(AutomationElement.AutomationIdProperty);
                cache.Add(AutomationElement.ControlTypeProperty);
                cache.Add(AutomationElement.IsEnabledProperty);
                cache.Add(AutomationElement.IsOffscreenProperty);
                cache.Add(AutomationElement.NameProperty);
                cache.Add(AutomationElement.BoundingRectangleProperty);
                using (cache.Activate())
                    nodes = root.FindAll(TreeScope.Subtree, Condition.TrueCondition);
            }
            Rect pet = Rect.Empty;
            int pets = 0, documents = 0;
            bool validPage = false;
            foreach (AutomationElement el in nodes)
            {
                var info = el.Cached;
                if (info.ControlType == ControlType.Document && info.AutomationId == "RootWebArea") documents++;
                if (Token(info.ClassName, "container")) validPage = true;
                if (Token(info.ClassName, "pet-dock-content") && Visible(info))
                {
                    pet = info.BoundingRectangle;
                    pets++;
                }
            }
            if (!validPage || documents != 1) return Frame.Wait("等待桌宠文档加载");
            Frame frame = new Frame();
            frame.Main = main;
            frame.Session = main.ToInt64().ToString() + "/" + web.ToInt64();
            if (pets == 0 && PetVisibility(main)==0) {
                frame.Hidden=true; frame.Block="桌宠已隐藏"; return frame;
            }
            if (pets != 1) return Frame.Wait("等待可识别的桌宠");
            int numbers = 0;
            foreach (AutomationElement el in nodes)
            {
                var info = el.Cached;
                Rect rect = info.BoundingRectangle;
                if (!Visible(info) || !NearPet(rect, pet)) continue;
                if (Token(info.ClassName,"reward-countdown"))
                {
                    var match=Regex.Match(info.Name ?? "",@"(\d{1,2}):([0-5]\d)");
                    if (match.Success)
                    {
                        int seconds=60*int.Parse(match.Groups[1].Value)+int.Parse(match.Groups[2].Value);
                        if(seconds<=1800)frame.Timers.Add(seconds);
                    }
                }
                if (info.ControlType == ControlType.Text)
                {
                    int n = ReadCount(info.Name);
                    if (n >= 0 && rect.IntersectsWith(pet) && rect.Y + rect.Height/2 > pet.Y + pet.Height * 0.68)
                    {
                        frame.Count = n;
                        numbers++;
                    }
                }
                if (!ReadyClass(info.ClassName, info.Name, Button(info), info.IsEnabled, true)) continue;
                object pattern;
                if (!el.TryGetCurrentPattern(InvokePattern.Pattern, out pattern)) continue;
                frame.Chests.Add(new Chest { Element = el, Side = Side(rect, pet), Bounds = rect, Pet = pet,
                    Window = main, Web = web, Css = info.ClassName });
            }
            if (numbers != 1) frame.Count = -1;
            if (frame.Chests.Count > 2) return Frame.Wait("宝箱按钮数量异常，已跳过");
            return frame;
        }

        internal static bool Invoke(Chest c)
        {
            if (!Live(c.Window, c.Web)) return false;
            var info = c.Element.Current;
            if (!ReadyClass(info.ClassName, info.Name, Button(info),
                info.IsEnabled, Visible(info)) || info.ClassName != c.Css || !NearPet(info.BoundingRectangle, c.Pet))
                return false;
            if (Math.Abs(info.BoundingRectangle.X - c.Bounds.X) > 10 ||
                Math.Abs(info.BoundingRectangle.Y - c.Bounds.Y) > 10) return false;
            object pattern;
            if (!c.Element.TryGetCurrentPattern(InvokePattern.Pattern, out pattern)) return false;
            ((InvokePattern)pattern).Invoke();
            return true;
        }
    }

    internal sealed class Chest
    {
        internal string Side, Css;
        internal AutomationElement Element;
        internal Rect Bounds, Pet;
        internal IntPtr Window, Web;
    }

    internal sealed class Frame
    {
        internal bool Hidden;
        internal IntPtr Main;
        internal readonly List<int> Timers = new List<int>();
        internal int Count = -1;
        internal string Session, Block;
        internal readonly List<Chest> Chests = new List<Chest>();
        internal static Frame Wait(string message) { return new Frame { Block = message }; }
    }
}
