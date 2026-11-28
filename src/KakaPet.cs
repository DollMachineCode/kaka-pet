using System;
using System.Collections.Generic;
using System.Drawing;
using System.Drawing.Drawing2D;
using System.Drawing.Imaging;
using System.Runtime.InteropServices;
using System.Text;
using System.Windows.Forms;
using System.Reflection;
using System.IO;
using Microsoft.Win32;

namespace KakaPet
{
    static class Program
    {
        [DllImport("user32.dll")]
        static extern bool SetProcessDPIAware();

        [STAThread]
        static void Main()
        {
            AppDomain.CurrentDomain.UnhandledException += delegate(object s, UnhandledExceptionEventArgs e)
            {
                try { File.AppendAllText(Path.Combine(Path.GetTempPath(), "kaka_error.log"), e.ExceptionObject.ToString() + "\r\n"); } catch { }
            };
            Application.ThreadException += delegate(object s, System.Threading.ThreadExceptionEventArgs e)
            {
                try { File.AppendAllText(Path.Combine(Path.GetTempPath(), "kaka_error.log"), e.Exception.ToString() + "\r\n"); } catch { }
            };
            Application.SetUnhandledExceptionMode(UnhandledExceptionMode.CatchException);
            try
            {
                try { SetProcessDPIAware(); } catch { }
                Application.EnableVisualStyles();
                Application.SetCompatibleTextRenderingDefault(false);
                Application.Run(new PetForm());
            }
            catch (Exception ex)
            {
                try { File.WriteAllText(Path.Combine(Path.GetTempPath(), "kaka_error.log"), ex.ToString()); }
                catch { }
            }
        }
    }

    class Anim
    {
        public string Name;
        public Bitmap Sheet;
        public int Count;
        public int[] Tops;
    }

    class PetForm : Form
    {
        const int BASE_CANVAS = 256;
        const int FRAME_MS = 80;
        const int ALPHA_HIT = 24;
        const int HANG_TOP_OFFSET = 135;
        const string SOUND_ALIAS = "kakaSnd";

        [StructLayout(LayoutKind.Sequential)] struct POINT { public int X, Y; }
        [StructLayout(LayoutKind.Sequential)] struct SIZE { public int cx, cy; }
        [StructLayout(LayoutKind.Sequential, Pack = 1)] struct BLENDFUNCTION
        {
            public byte BlendOp; public byte BlendFlags; public byte SourceConstantAlpha; public byte AlphaFormat;
        }

        [DllImport("user32.dll", SetLastError = true)]
        static extern bool UpdateLayeredWindow(IntPtr hWnd, IntPtr hdcDst, ref POINT pptDst, ref SIZE psize,
            IntPtr hdcSrc, ref POINT pptSrc, int crKey, ref BLENDFUNCTION pblend, int dwFlags);
        [DllImport("user32.dll")] static extern IntPtr GetDC(IntPtr hWnd);
        [DllImport("user32.dll")] static extern int ReleaseDC(IntPtr hWnd, IntPtr hDC);
        [DllImport("gdi32.dll")] static extern IntPtr CreateCompatibleDC(IntPtr hdc);
        [DllImport("gdi32.dll")] static extern bool DeleteDC(IntPtr hdc);
        [DllImport("gdi32.dll")] static extern IntPtr SelectObject(IntPtr hdc, IntPtr h);
        [DllImport("gdi32.dll")] static extern bool DeleteObject(IntPtr h);
        [DllImport("winmm.dll", CharSet = CharSet.Auto)]
        static extern int mciSendString(string cmd, StringBuilder ret, int retLen, IntPtr hwnd);

        Dictionary<string, Anim> anims = new Dictionary<string, Anim>();
        Dictionary<string, string> next = new Dictionary<string, string>();
        HashSet<string> looping = new HashSet<string>();
        Dictionary<string, string> sounds = new Dictionary<string, string>();
        Dictionary<string, string> soundPaths = new Dictionary<string, string>();
        Queue<string> chainRest = new Queue<string>();
        string[] randomPool;

        Anim current;
        bool currentLoop;
        int frameIndex;
        Timer tick, idleTimer;
        Random rnd = new Random();

        int posX, posY;
        bool hasSavedPos;
        float scale = 1f;
        int winSize = BASE_CANVAS;
        bool dragging, movedSinceDown;
        Point dragStart, windowStart;
        DateTime lastDown = DateTime.MinValue;
        bool dying;
        bool soundOn = true;

        enum Mode { Normal, Dragging, Hanging, Hiding }
        Mode mode = Mode.Normal;

        NotifyIcon tray;
        ContextMenuStrip menu;
        byte[] alphaMask;
        Bitmap canvas;
        string cfgPath;
        string assetDir;

        public PetForm()
        {
            FormBorderStyle = FormBorderStyle.None;
            ShowInTaskbar = false;
            TopMost = true;
            StartPosition = FormStartPosition.Manual;
            Size = new Size(winSize, winSize);
            BackColor = Color.Black;
            Text = "Kaka";
            KeyPreview = false;

            cfgPath = Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.ApplicationData), "KakaPet");
            Directory.CreateDirectory(cfgPath);
            cfgPath = Path.Combine(cfgPath, "config.ini");
            assetDir = Path.Combine(Path.GetTempPath(), "KakaPet");
            Directory.CreateDirectory(assetDir);

            LoadConfig();
            ApplyScale(scale);
            LoadAnims();
            LoadSounds();
            BuildGraph();
            PlaceInitial();
            SetupTray();

            tick = new Timer(); tick.Interval = FRAME_MS; tick.Tick += OnTick; tick.Start();
            idleTimer = new Timer(); idleTimer.Interval = 18000; idleTimer.Tick += OnIdle; idleTimer.Start();

            Play("Stand", true);
            if (mode == Mode.Hanging) { chainRest.Clear(); Play("Drag1", true); }
            else if (mode == Mode.Hiding) { chainRest.Clear(); Play("Hidden2", true); }
        }

        protected override CreateParams CreateParams
        {
            get
            {
                CreateParams cp = base.CreateParams;
                cp.ExStyle |= 0x00080000;   // WS_EX_LAYERED
                cp.ExStyle |= 0x00000080;   // WS_EX_TOOLWINDOW
                return cp;
            }
        }

        protected override void OnHandleCreated(EventArgs e)
        {
            base.OnHandleCreated(e);
            Render();
        }

        // ---------------- 配置 ----------------

        void LoadConfig()
        {
            try
            {
                if (!File.Exists(cfgPath)) return;
                foreach (string line in File.ReadAllLines(cfgPath))
                {
                    int i = line.IndexOf('=');
                    if (i <= 0) continue;
                    string k = line.Substring(0, i).Trim(), v = line.Substring(i + 1).Trim();
                    if (k == "scale") { float s; if (float.TryParse(v, out s) && s >= 0.5f && s <= 2f) scale = s; }
                    else if (k == "sound") soundOn = v != "0";
                    else if (k == "x") { int n; if (int.TryParse(v, out n)) { posX = n; hasSavedPos = true; } }
                    else if (k == "y") { int n; if (int.TryParse(v, out n)) { posY = n; hasSavedPos = true; } }
                    else if (k == "mode") { if (v == "Hanging") mode = Mode.Hanging; else if (v == "Hiding") mode = Mode.Hiding; }
                }
            }
            catch { }
        }

        void SaveConfig()
        {
            try
            {
                File.WriteAllText(cfgPath, string.Format("scale={0}\nsound={1}\nx={2}\ny={3}\nmode={4}\n",
                    scale, soundOn ? 1 : 0, posX, posY, mode.ToString()));
            }
            catch { }
        }

        void ApplyScale(float s)
        {
            scale = s;
            winSize = (int)Math.Round(BASE_CANVAS * s);
            alphaMask = new byte[winSize * winSize];
            if (canvas != null) canvas.Dispose();
            canvas = new Bitmap(winSize, winSize, PixelFormat.Format32bppArgb);
            Size = new Size(winSize, winSize);
        }

        // ---------------- 资源 ----------------

        void LoadAnims()
        {
            Assembly asm = Assembly.GetExecutingAssembly();
            string prefix = "";
            foreach (string n in asm.GetManifestResourceNames())
                if (n.EndsWith("sheet_Stand.png")) { prefix = n.Substring(0, n.Length - "sheet_Stand.png".Length); break; }

            for (int i = 0; i < AnimTable.Names.Length; i++)
            {
                string name = AnimTable.Names[i];
                int count = AnimTable.Frames[i];
                Stream s = asm.GetManifestResourceStream(prefix + "sheet_" + name + ".png");
                if (s == null) continue;
                using (s)
                {
                    Bitmap sheet = new Bitmap(s);
                    anims[name] = new Anim { Name = name, Sheet = sheet, Count = Math.Min(count, sheet.Width / BASE_CANVAS) };
                }
            }
        }

        int[] ComputeTops(Anim a)
        {
            int[] r = new int[a.Count];
            BitmapData bd = a.Sheet.LockBits(new Rectangle(0, 0, a.Sheet.Width, a.Sheet.Height), ImageLockMode.ReadOnly, PixelFormat.Format32bppArgb);
            try
            {
                int stride = bd.Stride;
                byte[] buf = new byte[stride * bd.Height];
                Marshal.Copy(bd.Scan0, buf, 0, buf.Length);
                for (int f = 0; f < a.Count; f++)
                {
                    int x0 = f * BASE_CANVAS;
                    int top = 0;
                    for (int y = 0; y < BASE_CANVAS; y++)
                    {
                        int off = y * stride + x0 * 4;
                        bool found = false;
                        for (int x = 0; x < BASE_CANVAS; x++)
                            if (buf[off + x * 4 + 3] > 16) { found = true; break; }
                        if (found) { top = y; break; }
                    }
                    r[f] = top;
                }
            }
            finally { a.Sheet.UnlockBits(bd); }
            return r;
        }

        void LoadSounds()
        {
            sounds["Happy"] = "happy";
            sounds["Arrogance"] = "arrogance";
            sounds["Bomb"] = "bomb";
            sounds["Bye"] = "bye";
            sounds["EatWatermelon"] = "watermelon";
            sounds["Scissor"] = "scissor";
            sounds["Sleep2"] = "sleep";

            Assembly asm = Assembly.GetExecutingAssembly();
            foreach (string key in new List<string>(sounds.Keys))
            {
                string file = sounds[key] + ".mp3";
                string path = Path.Combine(assetDir, file);
                try
                {
                    if (!File.Exists(path))
                    {
                        using (Stream s = asm.GetManifestResourceStream("snd." + file))
                        {
                            if (s == null) continue;
                            using (FileStream f = File.Create(path)) s.CopyTo(f);
                        }
                    }
                    soundPaths[key] = path;
                }
                catch { }
            }
        }

        void PlaySnd(string key)
        {
            if (!soundOn) return;
            string p;
            if (!soundPaths.TryGetValue(key, out p)) return;
            try
            {
                mciSendString("close " + SOUND_ALIAS, null, 0, IntPtr.Zero);
                if (mciSendString("open \"" + p + "\" type mpegvideo alias " + SOUND_ALIAS, null, 0, IntPtr.Zero) != 0) return;
                mciSendString("play " + SOUND_ALIAS, null, 0, IntPtr.Zero);
            }
            catch { }
        }

        void BuildGraph()
        {
            next["Hidden1"] = "Hidden2";
            next["Hidden3"] = "Hidden4";
            next["Scan1"] = "Scan2"; next["Scan2"] = "Scan3";
            next["Knife1"] = "Knife2"; next["Knife2"] = "Knife3";
            next["Sleep1"] = "Sleep2"; next["Sleep2"] = "Sleep3";
            next["Smog1"] = "Smog2";

            looping.Add("Stand");
            looping.Add("Drag1");
            looping.Add("Drag2");
            looping.Add("Hidden2");
            looping.Add("Hidden4");

            randomPool = new string[] {
                "Happy", "Arrogance", "Grimace", "EatWatermelon", "ScratchHead", "ShowTip",
                "Scan1", "Sleep1", "Smog1", "Knife1", "Bomb", "Scissor"
            };
        }

        void PlaceInitial()
        {
            Rectangle wa = Screen.PrimaryScreen.WorkingArea;
            bool valid = hasSavedPos
                && posX > wa.Left - winSize / 2 && posX < wa.Right
                && posY > -winSize && posY < wa.Bottom;
            if (!valid)
            {
                posX = wa.Right - winSize - 40;
                posY = wa.Bottom - winSize;
                mode = Mode.Normal;
            }
            else
            {
                if (mode == Mode.Hanging) posY = wa.Top;
                else posY = Math.Max(wa.Top, Math.Min(posY, wa.Bottom - 40));
                posX = Math.Max(wa.Left - winSize / 2, Math.Min(posX, wa.Right - 40));
            }
        }

        void SetupTray()
        {
            menu = new ContextMenuStrip();

            string[,] items = {
                {"随便来一个", "rand"}, {"吃西瓜", "EatWatermelon"}, {"睡觉", "Sleep1"},
                {"挠头", "ScratchHead"}, {"傲慢", "Arrogance"}, {"鬼脸", "Grimace"},
                {"讲解", "ShowTip"}, {"扫描", "Scan1"}, {"玩刀", "Knife1"},
                {"炸弹", "Bomb"}, {"剪子", "Scissor"}, {"喷雾", "Smog1"}, {"回到待机", "Stand"}
            };
            for (int i = 0; i < items.GetLength(0); i++)
            {
                string act = items[i, 1];
                ToolStripMenuItem mi = new ToolStripMenuItem(items[i, 0]);
                mi.Click += delegate { HandleMenuAction(act); };
                menu.Items.Add(mi);
            }

            ToolStripSeparator sep1 = new ToolStripSeparator();
            menu.Items.Add(sep1);

            ToolStripMenuItem sizeMenu = new ToolStripMenuItem("大小");
            float[] sizes = { 0.75f, 1.0f, 1.25f, 1.5f };
            string[] names = { "小  75%", "中  100%", "大  125%", "特大 150%" };
            for (int i = 0; i < sizes.Length; i++)
            {
                float s = sizes[i];
                ToolStripMenuItem mi = new ToolStripMenuItem(names[i]);
                mi.Checked = Math.Abs(scale - s) < 0.01f;
                mi.Click += delegate { ApplyScale(s); SaveConfig(); Render(); };
                sizeMenu.DropDownItems.Add(mi);
            }
            menu.Items.Add(sizeMenu);

            ToolStripMenuItem snd = new ToolStripMenuItem("声音");
            snd.Checked = soundOn;
            snd.Click += delegate(object s, EventArgs e)
            {
                soundOn = !soundOn;
                ((ToolStripMenuItem)s).Checked = soundOn;
                SaveConfig();
            };
            menu.Items.Add(snd);

            ToolStripMenuItem autostart = new ToolStripMenuItem("开机自启");
            autostart.Checked = IsAutoStart();
            autostart.Click += delegate(object s, EventArgs e)
            {
                bool on = !((ToolStripMenuItem)s).Checked;
                SetAutoStart(on);
                ((ToolStripMenuItem)s).Checked = on;
            };
            menu.Items.Add(autostart);

            ToolStripMenuItem top = new ToolStripMenuItem("总在最前");
            top.Checked = true;
            top.Click += delegate(object s, EventArgs e)
            {
                TopMost = !TopMost;
                ((ToolStripMenuItem)s).Checked = TopMost;
            };
            menu.Items.Add(top);

            menu.Items.Add(new ToolStripSeparator());
            ToolStripMenuItem quit = new ToolStripMenuItem("退出");
            quit.Click += delegate { Quit(); };
            menu.Items.Add(quit);

            tray = new NotifyIcon();
            tray.Text = "瑞星小狮子 卡卡";
            tray.ContextMenuStrip = menu;
            tray.Visible = true;
            try
            {
                Bitmap st = anims["Stand"].Sheet;
                using (Bitmap b = new Bitmap(32, 32))
                {
                    using (Graphics gi = Graphics.FromImage(b))
                        gi.DrawImage(st, new Rectangle(0, 0, 32, 32), new Rectangle(0, 0, BASE_CANVAS, BASE_CANVAS), GraphicsUnit.Pixel);
                    IntPtr h = b.GetHicon();
                    tray.Icon = Icon.FromHandle(h);
                }
            }
            catch { tray.Icon = SystemIcons.Application; }
            tray.DoubleClick += delegate { Play("EatWatermelon", false); };
        }

        const string RUN_KEY = @"Software\Microsoft\Windows\CurrentVersion\Run";
        const string RUN_NAME = "KakaPet";

        bool IsAutoStart()
        {
            try
            {
                using (RegistryKey k = Registry.CurrentUser.OpenSubKey(RUN_KEY, false))
                    return k != null && k.GetValue(RUN_NAME) != null;
            }
            catch { return false; }
        }

        void SetAutoStart(bool on)
        {
            try
            {
                using (RegistryKey k = Registry.CurrentUser.OpenSubKey(RUN_KEY, true))
                {
                    if (k == null) return;
                    if (on) k.SetValue(RUN_NAME, "\"" + Application.ExecutablePath + "\"");
                    else k.DeleteValue(RUN_NAME, false);
                }
            }
            catch { }
        }

        // ---------------- 播放 ----------------

        void Play(string name, bool loop)
        {
            if (!anims.ContainsKey(name)) { name = "Stand"; loop = true; }
            current = anims[name];
            currentLoop = loop;
            frameIndex = 0;
            if (sounds.ContainsKey(name)) PlaySnd(name);
        }

        void PlayDefault()
        {
            chainRest.Clear();
            switch (mode)
            {
                case Mode.Dragging: Play("Drag2", true); break;
                case Mode.Hanging: Play("Drag1", true); break;
                case Mode.Hiding: Play("Hidden2", true); break;
                default: Play("Stand", true); break;
            }
        }

        void OnTick(object s, EventArgs e)
        {
            if (dying) { Render(); return; }

            if (current == null || current.Count == 0) { PlayDefault(); }
            else if (currentLoop)
            {
                frameIndex = (frameIndex + 1) % current.Count;
            }
            else
            {
                frameIndex++;
                if (frameIndex >= current.Count)
                {
                    frameIndex = 0;
                    if (chainRest.Count > 0) Play(chainRest.Dequeue(), false);
                    else if (next.ContainsKey(current.Name)) { string nx = next[current.Name]; Play(nx, looping.Contains(nx)); }
                    else PlayDefault();
                }
            }
            Render();
        }

        void OnIdle(object s, EventArgs e)
        {
            if (dying || dragging) return;
            idleTimer.Interval = 18000 + rnd.Next(20000);
            if (mode != Mode.Normal) return;
            if (current == null || !currentLoop || current.Name != "Stand") return;
            Play(randomPool[rnd.Next(randomPool.Length)], false);
        }

        // ---------------- 绘制 ----------------

        void Render()
        {
            if (!IsHandleCreated || canvas == null || current == null) return;
            int fidx = Math.Min(frameIndex, current.Count - 1);
            Rectangle srcRect = new Rectangle(fidx * BASE_CANVAS, 0, BASE_CANVAS, BASE_CANVAS);

            using (Graphics g = Graphics.FromImage(canvas))
            {
                g.Clear(Color.Transparent);
                g.CompositingMode = CompositingMode.SourceOver;
                g.InterpolationMode = winSize >= BASE_CANVAS ? InterpolationMode.HighQualityBicubic
                                                             : InterpolationMode.HighQualityBilinear;
                g.PixelOffsetMode = PixelOffsetMode.HighQuality;
                g.SmoothingMode = SmoothingMode.None;

                // 挂在屏幕顶时把当前帧的内容顶端对齐到画布顶，免得狮子悬在半空
                int drawY = 0;
                if (mode == Mode.Hanging && !dragging && current != null)
                {
                    if (current.Tops == null) current.Tops = ComputeTops(current);
                    if (current.Tops.Length > 0)
                    {
                        int t = current.Tops[Math.Min(frameIndex, current.Tops.Length - 1)];
                        drawY = -(int)(t * scale);
                    }
                }
                if (drawY != 0) g.TranslateTransform(0, drawY);
                g.DrawImage(current.Sheet, new Rectangle(0, 0, winSize, winSize), srcRect, GraphicsUnit.Pixel);
                if (drawY != 0) g.ResetTransform();
            }
            BuildMask();

            IntPtr screenDc = GetDC(IntPtr.Zero);
            IntPtr memDc = CreateCompatibleDC(screenDc);
            IntPtr hBmp = canvas.GetHbitmap(Color.FromArgb(0));
            IntPtr old = SelectObject(memDc, hBmp);

            SIZE size = new SIZE { cx = winSize, cy = winSize };
            POINT src = new POINT { X = 0, Y = 0 };
            POINT dst = new POINT { X = posX, Y = posY };
            BLENDFUNCTION blend = new BLENDFUNCTION { BlendOp = 0, BlendFlags = 0, SourceConstantAlpha = 255, AlphaFormat = 1 };
            UpdateLayeredWindow(Handle, screenDc, ref dst, ref size, memDc, ref src, 0, ref blend, 2);

            SelectObject(memDc, old);
            DeleteObject(hBmp);
            DeleteDC(memDc);
            ReleaseDC(IntPtr.Zero, screenDc);
        }

        void BuildMask()
        {
            BitmapData bd = canvas.LockBits(new Rectangle(0, 0, winSize, winSize), ImageLockMode.ReadOnly, PixelFormat.Format32bppArgb);
            try
            {
                int stride = bd.Stride;
                byte[] row = new byte[stride];
                for (int y = 0; y < winSize; y++)
                {
                    Marshal.Copy(IntPtr.Add(bd.Scan0, y * stride), row, 0, stride);
                    int baseIdx = y * winSize;
                    for (int x = 0; x < winSize; x++)
                        alphaMask[baseIdx + x] = row[x * 4 + 3];
                }
            }
            finally { canvas.UnlockBits(bd); }
        }

        // ---------------- 鼠标 ----------------

        protected override void WndProc(ref Message m)
        {
            const int WM_NCHITTEST = 0x84;
            if (m.Msg == WM_NCHITTEST)
            {
                long lp = m.LParam.ToInt64();
                int sx = (short)(lp & 0xFFFF), sy = (short)((lp >> 16) & 0xFFFF);
                int lx = sx - posX, ly = sy - posY;
                if (lx >= 0 && ly >= 0 && lx < winSize && ly < winSize && alphaMask[ly * winSize + lx] > ALPHA_HIT)
                    m.Result = (IntPtr)1;
                else
                    m.Result = (IntPtr)(-1);
                return;
            }
            base.WndProc(ref m);
        }

        protected override void OnMouseDown(MouseEventArgs e)
        {
            base.OnMouseDown(e);
            if (dying) return;

            if (e.Button == MouseButtons.Right) { menu.Show(Cursor.Position); return; }
            if (e.Button != MouseButtons.Left) return;

            DateTime now = DateTime.Now;
            if ((now - lastDown).TotalMilliseconds < 320)
            {
                lastDown = DateTime.MinValue;
                dragging = false;
                Capture = false;
                Play("Grimace", false);
                return;
            }
            lastDown = now;

            dragging = true;
            movedSinceDown = false;
            dragStart = Cursor.Position;
            windowStart = new Point(posX, posY);
            Capture = true;
        }

        protected override void OnMouseMove(MouseEventArgs e)
        {
            base.OnMouseMove(e);
            if (!dragging || dying) return;

            Point cur = Cursor.Position;
            if (!movedSinceDown && Math.Abs(cur.X - dragStart.X) + Math.Abs(cur.Y - dragStart.Y) > 4)
            {
                movedSinceDown = true;
                chainRest.Clear();
                Play("Drag2", true);
            }
            if (!movedSinceDown) return;

            posX = windowStart.X + (cur.X - dragStart.X);
            posY = windowStart.Y + (cur.Y - dragStart.Y);
            Render();
        }

        protected override void OnMouseUp(MouseEventArgs e)
        {
            base.OnMouseUp(e);
            if (dying || e.Button != MouseButtons.Left) return;
            if (!dragging) return;
            dragging = false;
            Capture = false;

            if (!movedSinceDown)
            {
                if (mode == Mode.Hiding) { chainRest.Clear(); Play("Hidden3", false); chainRest.Enqueue("Hidden4"); }
                else if (mode == Mode.Normal) Play(randomPool[rnd.Next(randomPool.Length)], false);
                return;
            }

            Rectangle wa = Screen.PrimaryScreen.WorkingArea;

            if (posY <= wa.Top + 24)
            {
                // 窗口贴屏幕顶，渲染时按当前帧把内容顶端对齐，狮子就是挂在顶上了
                posY = wa.Top;
                posX = Math.Max(wa.Left, Math.Min(posX, wa.Right - winSize));
                mode = Mode.Hanging;
                chainRest.Clear();
                Play("Drag1", true);
            }
            else if (posX + winSize - (int)(20.5f * scale) >= wa.Right - 4)
            {
                posX = wa.Right - winSize + (int)(20.5f * scale);
                mode = Mode.Hiding;
                chainRest.Clear();
                Play("Hidden1", false);
            }
            else if (mode == Mode.Hiding)
            {
                mode = Mode.Normal;
                chainRest.Clear();
                Play("Hidden5", false);
            }
            else if (mode == Mode.Hanging)
            {
                mode = Mode.Normal;
                chainRest.Clear();
                Play("Drag3", false);
            }
            else
            {
                mode = Mode.Normal;
                chainRest.Clear();
                Play("Drag3", false);
            }

            if (mode == Mode.Hanging)
            {
                posY = Math.Min(posY, wa.Bottom - winSize / 2);
            }
            else
            {
                posY = Math.Max(wa.Top, Math.Min(posY, wa.Bottom - winSize / 2));
            }
            posX = Math.Max(wa.Left - winSize / 2, Math.Min(posX, wa.Right - 40));
            SaveConfig();
            Render();
        }

        void HandleMenuAction(string act)
        {
            if (dying) return;
            if (act == "rand") { Play(randomPool[rnd.Next(randomPool.Length)], false); return; }
            if (act == "Stand") { mode = Mode.Normal; chainRest.Clear(); Play("Stand", true); return; }
            mode = Mode.Normal;
            chainRest.Clear();
            Play(act, false);
        }

        void Quit()
        {
            if (dying) return;
            dying = true;
            SaveConfig();
            tick.Stop();
            idleTimer.Stop();
            chainRest.Clear();
            Play("Bye", false);
            Timer t = new Timer();
            t.Interval = 1500;
            t.Tick += delegate
            {
                t.Stop();
                try { mciSendString("close " + SOUND_ALIAS, null, 0, IntPtr.Zero); } catch { }
                tray.Visible = false;
                Close();
                Application.Exit();
            };
            t.Start();
        }

        protected override void OnFormClosing(FormClosingEventArgs e)
        {
            SaveConfig();
            base.OnFormClosing(e);
        }
    }
}
