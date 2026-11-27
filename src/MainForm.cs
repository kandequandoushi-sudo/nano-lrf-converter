using System;
using System.Collections;
using System.Collections.Generic;
using System.Diagnostics;
using System.Drawing;
using System.Drawing.Drawing2D;
using System.Globalization;
using System.IO;
using System.Runtime.InteropServices;
using System.Text;
using System.Text.RegularExpressions;
using System.Threading.Tasks;
using System.Windows.Forms;

namespace NanoLrfTool
{
    public class MainForm : Form
    {
        // ================= 基础字段 =================
        private readonly string baseDir;
        private string ffmpegPath;
        private readonly List<Job> jobs = new List<Job>();
        private bool running;
        private bool cancelRequested;
        private Process currentProcess;
        private string currentPart;

        private readonly List<Slot> slots = new List<Slot>();
        private string pythonPath;
        private string injectScript;
        private string patchScript;
        private bool templateReady;

        // ================= 控件 =================
        private GlassList listFiles;
        private TextBox txtOutput;
        private TextBox txtName;
        private ComboBox cboQuality;
        private CheckBox chkCompanion;
        private CheckBox chkKeepFps;
        private CheckBox chkHdr;
        private CheckBox chkCompatMode;
        private CheckBox chkGpu;
        private Label lblGpuStatus;
        private string gpuEncoder;
        private GlassBar barOverall;
        private Label lblPercent;
        private Label lblCurrent;
        private RichTextBox txtLog;
        private Button btnStart;
        private Button btnCancel;
        private Button btnAdd;
        private Button btnRemove;
        private Button btnClear;
        private Button btnOpenOut;
        private DropZone dropZone;

        // ================= 半透明壁纸 =================
        private Image backdrop;
        private string backdropPath;
        private bool gpuFallbackReported;

        private static readonly Color ColorBg = Color.FromArgb(236, 244, 251);
        private static readonly Color ColorCard = Color.White;
        private static readonly Color ColorDark = Color.FromArgb(15, 23, 42);
        private static readonly Color ColorAccent = Color.FromArgb(2, 132, 199);
        private static readonly Color ColorAccentLight = Color.FromArgb(14, 165, 233);
        private static readonly Color ColorMuted = Color.FromArgb(71, 85, 105);
        private static readonly Color ColorBorder = Color.FromArgb(148, 163, 184);
        private static readonly Color ColorGreen = Color.FromArgb(21, 128, 61);
        private static readonly Color ColorRed = Color.FromArgb(185, 28, 28);
        private static readonly Color ColorOrange = Color.FromArgb(180, 83, 9);

        private static readonly Color GlassFill = Color.FromArgb(210, 255, 255, 255);
        private static readonly Color GlassBorder = Color.FromArgb(150, 255, 255, 255);

        private static readonly HashSet<string> VideoExtensions = new HashSet<string>(StringComparer.OrdinalIgnoreCase)
        {
            ".mp4", ".mov", ".m4v", ".mkv", ".avi", ".flv", ".wmv", ".asf", ".ts", ".mts",
            ".m2ts", ".webm", ".3gp", ".3g2", ".mpg", ".mpeg", ".vob", ".rm", ".rmvb",
            ".f4v", ".ogv", ".divx", ".mxf", ".dat", ".mpe", ".mpv"
        };

        private static readonly QualityPreset[] Presets = new QualityPreset[]
        {
            new QualityPreset("流畅 540p · 1.2M", 960, 540, 23, "2M", "1.2M", "5.2"),
            new QualityPreset("均衡 720p · 1.8M", 1280, 720, 22, "4M", "1.8M", "5.2"),
            new QualityPreset("清晰 720p · 2.8M", 1280, 720, 20, "6M", "2.8M", "5.2")
        };

        public MainForm()
        {
            baseDir = AppDomain.CurrentDomain.BaseDirectory.TrimEnd(Path.DirectorySeparatorChar, Path.AltDirectorySeparatorChar);
            ffmpegPath = FindFfmpeg();

            Text = "DJI NANO LRF 转换器 v2.2  ·  MP4 → NANO 可播放 LRF";
            StartPosition = FormStartPosition.CenterScreen;
            MinimumSize = new Size(980, 720);
            Size = new Size(1060, 800);
            BackColor = ColorBg;
            Font = new Font("Microsoft YaHei UI", 9F, FontStyle.Regular, GraphicsUnit.Point);
            AutoScaleMode = AutoScaleMode.Dpi;
            AllowDrop = true;
            DoubleBuffered = true;
            ResizeRedraw = true;
            SetStyle(ControlStyles.OptimizedDoubleBuffer | ControlStyles.AllPaintingInWmPaint, true);
            try { Icon = Icon.ExtractAssociatedIcon(Application.ExecutablePath); } catch { }

            LoadBackdrop();
            BuildUi();
            LoadSettings();
            LoadTemplates();
            ApplyModeUi();

            DragEnter += OnDragEnter;
            DragLeave += OnDragLeave;
            DragDrop += OnDragDrop;
            FormClosing += OnFormClosing;
            Shown += delegate
            {
                if (!File.Exists(ffmpegPath))
                {
                    Log("未找到 ffmpeg.exe。请确认它与本程序在同一个文件夹中。", ColorRed);
                    lblCurrent.Text = "缺少 ffmpeg.exe，无法开始转换";
                    lblCurrent.ForeColor = ColorRed;
                }
                else
                {
                    Log("就绪。把视频拖进窗口，或点击“添加视频”。", ColorMuted);
                }
            };
        }

        private static string FindFfmpeg()
        {
            string dir = AppDomain.CurrentDomain.BaseDirectory;
            string p = Path.Combine(dir, "ffmpeg.exe");
            if (File.Exists(p)) return p;
            p = Path.Combine(dir, "bin", "ffmpeg.exe");
            if (File.Exists(p)) return p;
            return "ffmpeg";
        }

        private void LoadBackdrop()
        {
            string[] names = new string[] { "背景.jpg", "壁纸.jpg", "bg.jpg" };
            foreach (string name in names)
            {
                string p = Path.Combine(baseDir, name);
                if (!File.Exists(p)) continue;
                try
                {
                    using (FileStream fs = new FileStream(p, FileMode.Open, FileAccess.Read, FileShare.ReadWrite))
                    using (Image img = Image.FromStream(fs))
                    {
                        backdrop = new Bitmap(img);
                        backdropPath = p;
                    }
                    return;
                }
                catch { }
            }
        }

        protected override void OnPaintBackground(PaintEventArgs e)
        {
            if (backdrop == null)
            {
                base.OnPaintBackground(e);
                return;
            }
            Rectangle r = ClientRectangle;
            if (r.Width <= 0 || r.Height <= 0) return;

            e.Graphics.InterpolationMode = InterpolationMode.HighQualityBicubic;
            e.Graphics.PixelOffsetMode = PixelOffsetMode.HighQuality;
            e.Graphics.SmoothingMode = SmoothingMode.HighQuality;

            float scale = Math.Max((float)r.Width / backdrop.Width, (float)r.Height / backdrop.Height);
            int w = (int)Math.Ceiling(backdrop.Width * scale);
            int h = (int)Math.Ceiling(backdrop.Height * scale);
            e.Graphics.DrawImage(backdrop, new Rectangle((r.Width - w) / 2, (r.Height - h) / 2, w, h));

            using (LinearGradientBrush veil = new LinearGradientBrush(r,
                Color.FromArgb(46, 255, 255, 255), Color.FromArgb(18, 255, 255, 255),
                LinearGradientMode.Vertical))
            {
                e.Graphics.FillRectangle(veil, r);
            }
        }

        protected override void OnFormClosed(FormClosedEventArgs e)
        {
            if (backdrop != null)
            {
                backdrop.Dispose();
                backdrop = null;
            }
            base.OnFormClosed(e);
        }

        private void LoadTemplates()
        {
            string dir = Path.Combine(baseDir, "模板");
            slots.Clear();
            try
            {
                if (Directory.Exists(dir))
                {
                    string[] lrfs = Directory.GetFiles(dir, "*.LRF");
                    Array.Sort(lrfs, StringComparer.OrdinalIgnoreCase);
                    foreach (string lrf in lrfs)
                    {
                        string b = Path.GetFileNameWithoutExtension(lrf);
                        string mp4 = Path.Combine(dir, b + ".MP4");
                        if (!File.Exists(mp4)) continue;
                        string uid = ReadUid(lrf);
                        if (uid == null) continue;
                        Slot s = new Slot();
                        s.Base = b;
                        s.Uid = uid;
                        s.LrfPath = lrf;
                        s.Mp4Path = mp4;
                        slots.Add(s);
                    }
                }
            }
            catch (Exception ex)
            {
                Log("扫描占位槽失败：" + ex.Message, ColorRed);
            }

            pythonPath = Path.Combine(baseDir, "python", "python.exe");
            injectScript = Path.Combine(baseDir, "工具脚本", "inject_dji.py");
            patchScript = Path.Combine(baseDir, "工具脚本", "patch_mp4_udta.py");

            templateReady = slots.Count > 0 &&
                            File.Exists(pythonPath) && File.Exists(injectScript) && File.Exists(patchScript);
            if (slots.Count == 0)
            {
                Log("还没有占位槽：把相机录的一段 LRF + MP4 成对放进“模板”文件夹，再重启本程序。", ColorRed);
            }
            else if (!File.Exists(pythonPath) || !File.Exists(injectScript) || !File.Exists(patchScript))
            {
                Log("注入组件不完整：缺少 python\\python.exe 或 工具脚本\\ 下的脚本。", ColorRed);
            }
            if (!templateReady)
            {
                Log("补齐上面的内容后重启本程序，即可开始转换。", ColorMuted);
            }
            else
            {
                Log("已加载 " + slots.Count + " 个占位槽。", ColorMuted);
                for (int i = 0; i < slots.Count && i < 12; i++)
                    Log("  槽 " + (i + 1) + "：" + slots[i].Base + "（UID " + slots[i].Uid + "）", ColorMuted);
                if (slots.Count > 12) Log("  …… 其余 " + (slots.Count - 12) + " 个槽", ColorMuted);
            }
        }

        private static string ReadUid(string lrfPath)
        {
            try
            {
                byte[] b = File.ReadAllBytes(lrfPath);
                int pos = 0;
                while (pos + 8 <= b.Length)
                {
                    long size = ReadU32(b, pos);
                    int hdr = 8;
                    if (size == 1)
                    {
                        if (pos + 16 > b.Length) break;
                        size = ReadU64(b, pos + 8);
                        hdr = 16;
                    }
                    if (size < 8 || pos + size > b.Length) break;
                    string type = BoxType(b, pos + 4);
                    if (type == "moov")
                    {
                        string uid = FindUidInUdta(b, pos + hdr, (int)(pos + size));
                        if (uid != null) return uid;
                    }
                    pos += (int)size;
                }
            }
            catch { }
            return null;
        }

        private static string FindUidInUdta(byte[] b, int start, int end)
        {
            int pos = start;
            while (pos + 8 <= end)
            {
                long size = ReadU32(b, pos);
                int hdr = 8;
                if (size == 1)
                {
                    if (pos + 16 > end) break;
                    size = ReadU64(b, pos + 8);
                    hdr = 16;
                }
                if (size < 8 || pos + size > end) break;
                string type = BoxType(b, pos + 4);
                if (type == "udta")
                {
                    int u = pos + hdr;
                    int uend = (int)(pos + size);
                    while (u + 8 <= uend)
                    {
                        long us = ReadU32(b, u);
                        int uh = 8;
                        if (us == 1)
                        {
                            if (u + 16 > uend) break;
                            us = ReadU64(b, u + 8);
                            uh = 16;
                        }
                        if (us < 8 || u + us > uend) break;
                        if (b[u + 4] == 0xA9 && b[u + 5] == 0x75 && b[u + 6] == 0x69 && b[u + 7] == 0x64)
                        {
                            if (us >= 12 && u + uh + 4 <= uend)
                            {
                                int d = u + uh;
                                return b[d].ToString("x2") + b[d+1].ToString("x2") +
                                       b[d+2].ToString("x2") + b[d+3].ToString("x2");
                            }
                        }
                        u += (int)us;
                    }
                }
                pos += (int)size;
            }
            return null;
        }

        private static long ReadU32(byte[] b, int o)
        {
            return ((long)b[o] << 24) | ((long)b[o+1] << 16) | ((long)b[o+2] << 8) | (long)b[o+3];
        }

        private static long ReadU64(byte[] b, int o)
        {
            long v = 0;
            for (int i = 0; i < 8; i++) v = (v << 8) | (long)b[o + i];
            return v;
        }

        private static string BoxType(byte[] b, int o)
        {
            return new string(new char[] { (char)b[o], (char)b[o+1], (char)b[o+2], (char)b[o+3] });
        }

        private void UpdateGpuStatusLabel()
        {
            if (lblGpuStatus == null) return;
            if (!chkGpu.Checked)
            {
                lblGpuStatus.Text = "GPU：未启用（默认 CPU，最稳）";
                lblGpuStatus.ForeColor = ColorMuted;
            }
            else if (string.IsNullOrEmpty(gpuEncoder) && gpuFallbackReported)
            {
                lblGpuStatus.Text = "GPU：编码失败，已自动回退 CPU";
                lblGpuStatus.ForeColor = ColorOrange;
            }
            else if (string.IsNullOrEmpty(gpuEncoder))
            {
                lblGpuStatus.Text = "GPU：已勾选，开始转换时自动检测";
                lblGpuStatus.ForeColor = ColorAccent;
            }
            else
            {
                lblGpuStatus.Text = "GPU：已启用 " + GpuName(gpuEncoder);
                lblGpuStatus.ForeColor = ColorGreen;
            }
        }

        private static string GpuName(string enc)
        {
            if (enc == "h264_nvenc") return "NVIDIA NVENC";
            if (enc == "h264_amf") return "AMD AMF";
            if (enc == "h264_qsv") return "Intel QSV";
            return enc;
        }

        private bool EncoderListHas(string name)
        {
            try
            {
                ProcessStartInfo psi = new ProcessStartInfo();
                psi.FileName = ffmpegPath;
                psi.Arguments = "-hide_banner -encoders";
                psi.UseShellExecute = false;
                psi.CreateNoWindow = true;
                psi.RedirectStandardOutput = true;
                psi.RedirectStandardError = true;
                using (Process p = new Process())
                {
                    p.StartInfo = psi;
                    p.Start();
                    string txt = p.StandardOutput.ReadToEnd() + p.StandardError.ReadToEnd();
                    p.WaitForExit(10000);
                    return txt.IndexOf(name, StringComparison.OrdinalIgnoreCase) >= 0;
                }
            }
            catch { return false; }
        }

        // 与正式编码共用同一组 GPU 参数，避免“检测能过、正式编码却失败”
        private static void AddGpuEncoderArgs(List<string> a, string encoder, string target, string maxRate, string buf, string fpsStr)
        {
            a.Add("-c:v");
            a.Add(encoder);
            if (encoder == "h264_nvenc")
            {
                a.Add("-preset"); a.Add("p5");
                a.Add("-tune"); a.Add("hq");
                a.Add("-rc"); a.Add("vbr");
            }
            else if (encoder == "h264_amf")
            {
                a.Add("-quality"); a.Add("balanced");
                a.Add("-rc"); a.Add("vbr_peak");
            }
            else if (encoder == "h264_qsv")
            {
                a.Add("-preset"); a.Add("medium");
            }
            a.Add("-b:v"); a.Add(target);
            a.Add("-maxrate"); a.Add(maxRate);
            a.Add("-bufsize"); a.Add(buf);
            a.Add("-profile:v"); a.Add("high");
            a.Add("-level:v"); a.Add("4.1");
            a.Add("-bf"); a.Add("0");
            a.Add("-refs"); a.Add("1");
            a.Add("-g"); a.Add(fpsStr);
            a.Add("-pix_fmt"); a.Add(encoder == "h264_qsv" ? "nv12" : "yuv420p");
        }

        private bool TestEncoder(string name, out string error)
        {
            error = null;
            try
            {
                List<string> a = new List<string>();
                a.Add("-hide_banner");
                a.Add("-v"); a.Add("error");
                a.Add("-f"); a.Add("lavfi");
                a.Add("-i"); a.Add("color=c=black:s=1280x720:r=30");
                a.Add("-frames:v"); a.Add("8");
                AddGpuEncoderArgs(a, name, "1.8M", "4M", "8M", "30");
                a.Add("-an");
                a.Add("-f"); a.Add("null"); a.Add("-");

                ProcessStartInfo psi = new ProcessStartInfo();
                psi.FileName = ffmpegPath;
                psi.Arguments = JoinArgs(a);
                psi.UseShellExecute = false;
                psi.CreateNoWindow = true;
                psi.RedirectStandardOutput = true;
                psi.RedirectStandardError = true;
                using (Process p = new Process())
                {
                    p.StartInfo = psi;
                    p.Start();
                    string o = p.StandardOutput.ReadToEnd();
                    string e = p.StandardError.ReadToEnd();
                    if (!p.WaitForExit(20000))
                    {
                        try { p.Kill(); } catch { }
                        error = "检测超时";
                        return false;
                    }
                    error = LastLine(e);
                    return p.ExitCode == 0;
                }
            }
            catch (Exception ex)
            {
                error = ex.Message;
                return false;
            }
        }

        private static string LastLine(string text)
        {
            if (string.IsNullOrEmpty(text)) return null;
            string[] lines = text.Split(new char[] { '\r', '\n' }, StringSplitOptions.RemoveEmptyEntries);
            for (int i = lines.Length - 1; i >= 0; i--)
            {
                string s = lines[i].Trim();
                if (s.Length > 0)
                {
                    if (s.Length > 180) s = s.Substring(0, 180) + "…";
                    return s;
                }
            }
            return null;
        }

        private string DetectGpuEncoder()
        {
            string[] names = new string[] { "h264_nvenc", "h264_amf", "h264_qsv" };
            foreach (string n in names)
            {
                if (!EncoderListHas(n)) continue;
                Log("检测显卡编码器：" + GpuName(n) + " …", ColorMuted);
                string err;
                if (TestEncoder(n, out err))
                {
                    Log("检测通过：" + GpuName(n) + " 可用。", ColorGreen);
                    return n;
                }
                Log(GpuName(n) + " 不可用，跳过。" + (string.IsNullOrEmpty(err) ? "" : "（" + err + "）"), ColorMuted);
            }
            return null;
        }

        private string SlotSummary()
        {
            if (slots.Count == 0) return "";
            if (slots.Count == 1) return slots[0].Base;
            return "多槽批量：" + slots.Count + " 个";
        }

        private void ApplyModeUi()
        {
            if (txtName == null) return;
            chkCompatMode.Checked = true;
            txtName.Text = SlotSummary();
            txtName.ReadOnly = true;
            chkCompanion.Checked = true;
            UpdateGpuStatusLabel();
        }

        private static string NewUid()
        {
            byte[] b = Guid.NewGuid().ToByteArray();
            return b[0].ToString("x2") + b[1].ToString("x2") + b[2].ToString("x2") + b[3].ToString("x2");
        }

        // ================= 界面 =================
        private void BuildUi()
        {
            TableLayoutPanel main = new GlassTable();
            main.Dock = DockStyle.Fill;
            main.ColumnCount = 1;
            main.RowCount = 8;
            main.Padding = new Padding(16, 12, 16, 10);
            main.BackColor = Color.Transparent;
            main.RowStyles.Add(new RowStyle(SizeType.Absolute, 88));
            main.RowStyles.Add(new RowStyle(SizeType.Absolute, 92));
            main.RowStyles.Add(new RowStyle(SizeType.Absolute, 44));
            main.RowStyles.Add(new RowStyle(SizeType.Percent, 100));
            main.RowStyles.Add(new RowStyle(SizeType.Absolute, 138));
            main.RowStyles.Add(new RowStyle(SizeType.Absolute, 84));
            main.RowStyles.Add(new RowStyle(SizeType.Absolute, 122));
            main.RowStyles.Add(new RowStyle(SizeType.Absolute, 24));
            Controls.Add(main);

            main.Controls.Add(BuildHeader(), 0, 0);
            main.Controls.Add(BuildDropZone(), 0, 1);
            main.Controls.Add(BuildToolbar(), 0, 2);
            main.Controls.Add(BuildList(), 0, 3);
            main.Controls.Add(BuildSettings(), 0, 4);
            main.Controls.Add(BuildProgress(), 0, 5);
            main.Controls.Add(BuildLog(), 0, 6);
            main.Controls.Add(BuildFooter(), 0, 7);
        }

        private Control BuildHeader()
        {
            Panel p = new GlassPanel();
            p.Dock = DockStyle.Fill;
            p.Margin = new Padding(0, 0, 0, 10);
            p.Paint += delegate(object sender, PaintEventArgs e)
            {
                e.Graphics.SmoothingMode = SmoothingMode.AntiAlias;
                Rectangle r = new Rectangle(0, 0, p.Width - 1, p.Height - 1);
                using (GraphicsPath path = UiGfx.RoundedRect(r, 12))
                {
                    using (LinearGradientBrush b = new LinearGradientBrush(
                        new Rectangle(0, 0, Math.Max(1, p.Width), Math.Max(1, p.Height)),
                        Color.FromArgb(226, 255, 255, 255), Color.FromArgb(190, 224, 242, 254),
                        LinearGradientMode.Horizontal))
                    {
                        e.Graphics.FillPath(b, path);
                    }
                    using (Pen pen = new Pen(Color.FromArgb(180, 255, 255, 255), 1f))
                    {
                        e.Graphics.DrawPath(pen, path);
                    }
                }
                using (SolidBrush accent = new SolidBrush(ColorAccent))
                {
                    e.Graphics.FillRectangle(accent, 12, p.Height - 4, Math.Max(0, p.Width - 24), 3);
                }
            };

            Label title = new Label();
            title.Text = "DJI NANO  LRF 转换器";
            title.ForeColor = ColorDark;
            title.Font = new Font("Microsoft YaHei UI", 17F, FontStyle.Bold, GraphicsUnit.Point);
            title.AutoSize = true;
            title.Location = new Point(22, 9);
            title.BackColor = Color.Transparent;
            p.Controls.Add(title);

            Label sub = new Label();
            sub.Text = "替换模式已通过 NANO 实测  ·  NVIDIA / Intel GPU 已验证  ·  绿色免安装";
            sub.ForeColor = Color.FromArgb(51, 65, 85);
            sub.Font = new Font("Microsoft YaHei UI", 9F, FontStyle.Regular, GraphicsUnit.Point);
            sub.AutoSize = true;
            sub.Location = new Point(24, 52);
            sub.BackColor = Color.Transparent;
            p.Controls.Add(sub);

            Label tag = new Label();
            tag.Text = "v2.2 · 720p / H.264 / 无 B 帧";
            tag.ForeColor = Color.FromArgb(3, 105, 161);
            tag.BackColor = Color.FromArgb(224, 242, 254);
            tag.Font = new Font("Microsoft YaHei UI", 8.5F, FontStyle.Regular, GraphicsUnit.Point);
            tag.AutoSize = true;
            tag.Padding = new Padding(9, 5, 9, 5);
            tag.Anchor = AnchorStyles.Top | AnchorStyles.Right;
            tag.Location = new Point(p.Width - 220, 20);
            p.Controls.Add(tag);
            p.Resize += delegate { tag.Left = p.Width - tag.Width - 18; };
            return p;
        }

        private Control BuildDropZone()
        {
            dropZone = new DropZone();
            dropZone.Dock = DockStyle.Fill;
            dropZone.Margin = new Padding(0, 0, 0, 10);
            dropZone.Click += delegate { ShowOpenDialog(); };

            Label icon = new Label();
            icon.Text = "＋";
            icon.Font = new Font("Microsoft YaHei UI", 24F, FontStyle.Bold, GraphicsUnit.Point);
            icon.ForeColor = ColorAccentLight;
            icon.AutoSize = true;
            icon.BackColor = Color.Transparent;
            icon.Location = new Point(24, 18);
            icon.Click += delegate { ShowOpenDialog(); };
            dropZone.Controls.Add(icon);

            Label main = new Label();
            main.Text = "把视频拖到这里，或点击选择文件";
            main.Font = new Font("Microsoft YaHei UI", 11F, FontStyle.Bold, GraphicsUnit.Point);
            main.ForeColor = ColorDark;
            main.AutoSize = true;
            main.BackColor = Color.Transparent;
            main.Location = new Point(66, 21);
            main.Click += delegate { ShowOpenDialog(); };
            dropZone.Controls.Add(main);

            Label hint = new Label();
            hint.Text = "支持 MP4 / MOV / MKV / AVI / FLV / TS / WEBM 等常见格式，可一次拖入多个";
            hint.Font = new Font("Microsoft YaHei UI", 8.5F, FontStyle.Regular, GraphicsUnit.Point);
            hint.ForeColor = ColorMuted;
            hint.AutoSize = true;
            hint.BackColor = Color.Transparent;
            hint.Location = new Point(68, 50);
            hint.Click += delegate { ShowOpenDialog(); };
            dropZone.Controls.Add(hint);

            EnableDrop(dropZone);
            return dropZone;
        }

        private void EnableDrop(Control c)
        {
            c.AllowDrop = true;
            c.DragEnter += OnDragEnter;
            c.DragLeave += OnDragLeave;
            c.DragDrop += OnDragDrop;
            foreach (Control child in c.Controls) EnableDrop(child);
        }

        private Control BuildToolbar()
        {
            FlowLayoutPanel p = new FlowLayoutPanel();
            p.Dock = DockStyle.Fill;
            p.Margin = new Padding(0, 0, 0, 8);
            p.FlowDirection = FlowDirection.LeftToRight;
            p.WrapContents = false;
            p.BackColor = Color.Transparent;

            btnAdd = MakeButton("＋  添加视频", true);
            btnAdd.Width = 132;
            btnAdd.Click += delegate { ShowOpenDialog(); };

            btnRemove = MakeButton("移除选中", false);
            btnRemove.Width = 88;
            btnRemove.Click += delegate { RemoveSelected(); };

            btnClear = MakeButton("清空列表", false);
            btnClear.Width = 88;
            btnClear.Click += delegate { ClearList(); };

            btnOpenOut = MakeButton("打开输出目录", false);
            btnOpenOut.Width = 130;
            btnOpenOut.Click += delegate { OpenOutputFolder(); };

            Label hint = new Label();
            hint.Text = "完成后：把 .LRF + 同名 .MP4 一起拷入 DCIM\\DJI_001";
            hint.AutoSize = true;
            hint.ForeColor = ColorMuted;
            hint.Margin = new Padding(10, 9, 0, 0);

            p.Controls.Add(btnAdd);
            p.Controls.Add(btnRemove);
            p.Controls.Add(btnClear);
            p.Controls.Add(btnOpenOut);
            p.Controls.Add(hint);
            return p;
        }

        private Control BuildList()
        {
            ListHost host = new ListHost();
            host.Dock = DockStyle.Fill;
            host.Margin = new Padding(0, 0, 0, 10);
            host.MaxChildHeight = 520;

            listFiles = new GlassList();
            listFiles.Font = new Font("Microsoft YaHei UI", 9F, FontStyle.Regular, GraphicsUnit.Point);
            listFiles.AllowDrop = true;
            listFiles.DragEnter += OnDragEnter;
            listFiles.DragDrop += OnDragDrop;
            listFiles.DragLeave += OnDragLeave;

            host.Child = listFiles;
            host.Controls.Add(listFiles);
            host.LayoutChild();
            return host;
        }

        private Control BuildSettings()
        {
            CardPanel card = new CardPanel();
            card.Dock = DockStyle.Fill;
            card.Margin = new Padding(0, 0, 0, 10);
            card.Padding = new Padding(12, 8, 12, 8);

            GlassTable t = new GlassTable();
            t.Dock = DockStyle.Fill;
            t.ColumnCount = 8;
            t.RowCount = 3;
            t.BackColor = Color.Transparent;
            t.ColumnStyles.Add(new ColumnStyle(SizeType.Absolute, 70));
            t.ColumnStyles.Add(new ColumnStyle(SizeType.Absolute, 170));
            t.ColumnStyles.Add(new ColumnStyle(SizeType.Absolute, 218));
            t.ColumnStyles.Add(new ColumnStyle(SizeType.Absolute, 126));
            t.ColumnStyles.Add(new ColumnStyle(SizeType.Absolute, 58));
            t.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 100));
            t.ColumnStyles.Add(new ColumnStyle(SizeType.Absolute, 70));
            t.ColumnStyles.Add(new ColumnStyle(SizeType.Absolute, 82));
            t.RowStyles.Add(new RowStyle(SizeType.Percent, 33.34F));
            t.RowStyles.Add(new RowStyle(SizeType.Percent, 33.33F));
            t.RowStyles.Add(new RowStyle(SizeType.Percent, 33.33F));
            card.Controls.Add(t);

            Label l1 = MakeLabel("输出目录");
            t.Controls.Add(l1, 0, 0);

            txtOutput = new TextBox();
            txtOutput.Dock = DockStyle.Fill;
            txtOutput.Margin = new Padding(0, 4, 6, 4);
            txtOutput.BorderStyle = BorderStyle.FixedSingle;
            txtOutput.BackColor = Color.FromArgb(252, 253, 255);
            txtOutput.Text = Path.Combine(baseDir, "输出");
            t.Controls.Add(txtOutput, 1, 0);
            t.SetColumnSpan(txtOutput, 3);

            Label ln = MakeLabel("文件名");
            t.Controls.Add(ln, 4, 0);

            txtName = new TextBox();
            txtName.Dock = DockStyle.Fill;
            txtName.Margin = new Padding(0, 4, 6, 4);
            txtName.ForeColor = ColorDark;
            txtName.BorderStyle = BorderStyle.FixedSingle;
            txtName.BackColor = Color.FromArgb(244, 249, 254);
            t.Controls.Add(txtName, 5, 0);

            Button browse = MakeButton("浏览…", false);
            browse.Dock = DockStyle.Fill;
            browse.Margin = new Padding(0, 3, 6, 3);
            browse.Click += delegate
            {
                FolderBrowserDialog f = new FolderBrowserDialog();
                f.Description = "选择转换后的输出文件夹";
                if (Directory.Exists(txtOutput.Text)) f.SelectedPath = txtOutput.Text;
                if (f.ShowDialog(this) == DialogResult.OK) txtOutput.Text = f.SelectedPath;
            };
            t.Controls.Add(browse, 6, 0);

            Button open = MakeButton("打开", false);
            open.Dock = DockStyle.Fill;
            open.Margin = new Padding(0, 3, 0, 3);
            open.Click += delegate { OpenOutputFolder(); };
            t.Controls.Add(open, 7, 0);

            Label l2 = MakeLabel("画质");
            t.Controls.Add(l2, 0, 1);

            cboQuality = new ComboBox();
            cboQuality.Dock = DockStyle.Fill;
            cboQuality.DropDownStyle = ComboBoxStyle.DropDownList;
            cboQuality.FlatStyle = FlatStyle.Flat;
            cboQuality.BackColor = Color.FromArgb(252, 253, 255);
            cboQuality.Margin = new Padding(0, 4, 8, 4);
            foreach (QualityPreset q in Presets) cboQuality.Items.Add(q);
            cboQuality.SelectedIndex = 1;
            t.Controls.Add(cboQuality, 1, 1);

            chkCompanion = MakeCheck("配套 MP4（必需）", true);
            chkCompanion.Dock = DockStyle.Fill;
            chkCompanion.Margin = new Padding(0, 4, 4, 4);
            chkCompanion.Enabled = false;
            t.Controls.Add(chkCompanion, 2, 1);

            chkKeepFps = MakeCheck("保持帧率", true);
            chkKeepFps.Dock = DockStyle.Fill;
            chkKeepFps.Margin = new Padding(0, 4, 4, 4);
            t.Controls.Add(chkKeepFps, 3, 1);

            chkHdr = MakeCheck("HDR 转 SDR", true);
            chkHdr.Dock = DockStyle.Fill;
            chkHdr.Margin = new Padding(0, 4, 4, 4);
            t.Controls.Add(chkHdr, 4, 1);
            t.SetColumnSpan(chkHdr, 2);

            chkCompatMode = MakeCheck("替换模式", true);
            chkCompatMode.Dock = DockStyle.Fill;
            chkCompatMode.Margin = new Padding(0, 4, 0, 4);
            chkCompatMode.Enabled = false;
            chkCompatMode.CheckedChanged += delegate { ApplyModeUi(); };
            t.Controls.Add(chkCompatMode, 6, 1);
            t.SetColumnSpan(chkCompatMode, 2);

            chkGpu = MakeCheck("GPU 加速（失败自动回退 CPU）", false);
            chkGpu.Dock = DockStyle.Fill;
            chkGpu.Margin = new Padding(0, 4, 4, 4);
            chkGpu.CheckedChanged += delegate { UpdateGpuStatusLabel(); };
            t.Controls.Add(chkGpu, 0, 2);
            t.SetColumnSpan(chkGpu, 3);

            lblGpuStatus = new Label();
            lblGpuStatus.Text = "GPU：未启用（默认 CPU）";
            lblGpuStatus.Dock = DockStyle.Fill;
            lblGpuStatus.TextAlign = ContentAlignment.MiddleLeft;
            lblGpuStatus.ForeColor = ColorMuted;
            lblGpuStatus.BackColor = Color.Transparent;
            lblGpuStatus.AutoEllipsis = true;
            t.Controls.Add(lblGpuStatus, 3, 2);
            t.SetColumnSpan(lblGpuStatus, 5);

            ToolTip tip = new ToolTip();
            tip.SetToolTip(chkCompanion, "NANO 相册需要原厂 HEVC MP4 做引导，程序会自动生成，不能关闭。");
            tip.SetToolTip(chkKeepFps, "默认开启，保留 24/25 帧原节奏；高于 30 帧仍降到 30。");
            tip.SetToolTip(chkHdr, "手机 HDR 视频自动转换到普通色彩，避免在 NANO 上发灰。");
            tip.SetToolTip(txtName, "替换模式使用模板文件名，自动对应占位槽。");
            tip.SetToolTip(chkCompatMode, "NANO 只认相机数据库里已有的条目。新增模式经测试不识别，已固定为替换模式：一个占位槽对应一个视频。");
            tip.SetToolTip(chkGpu, "勾选后自动检测 NVIDIA NVENC / AMD AMF / Intel QSV。检测不到或编码失败会自动回退 CPU，不会中断任务。默认关闭，最稳。");

            return card;
        }

        private Control BuildProgress()
        {
            CardPanel card = new CardPanel();
            card.Dock = DockStyle.Fill;
            card.Margin = new Padding(0, 0, 0, 10);
            card.Padding = new Padding(12, 8, 12, 8);

            Label l = new Label();
            l.Text = "总进度";
            l.AutoSize = true;
            l.ForeColor = ColorDark;
            l.BackColor = Color.Transparent;
            l.Font = new Font("Microsoft YaHei UI", 9F, FontStyle.Bold, GraphicsUnit.Point);
            l.Location = new Point(14, 8);
            card.Controls.Add(l);

            barOverall = new GlassBar();
            barOverall.Location = new Point(78, 9);
            barOverall.Height = 18;
            barOverall.Width = 400;
            barOverall.Anchor = AnchorStyles.Top | AnchorStyles.Left;
            barOverall.Minimum = 0;
            barOverall.Maximum = 100;
            card.Controls.Add(barOverall);

            lblPercent = new Label();
            lblPercent.Text = "0%";
            lblPercent.AutoSize = true;
            lblPercent.ForeColor = ColorAccent;
            lblPercent.BackColor = Color.Transparent;
            lblPercent.Font = new Font("Microsoft YaHei UI", 9.5F, FontStyle.Bold, GraphicsUnit.Point);
            lblPercent.Location = new Point(486, 8);
            lblPercent.Anchor = AnchorStyles.Top | AnchorStyles.Right;
            card.Controls.Add(lblPercent);

            lblCurrent = new Label();
            lblCurrent.Text = "等待添加视频";
            lblCurrent.AutoSize = false;
            lblCurrent.AutoEllipsis = true;
            lblCurrent.ForeColor = ColorMuted;
            lblCurrent.BackColor = Color.Transparent;
            lblCurrent.Location = new Point(14, 40);
            lblCurrent.Height = 24;
            lblCurrent.Width = 400;
            lblCurrent.Anchor = AnchorStyles.Top | AnchorStyles.Left;
            card.Controls.Add(lblCurrent);

            btnStart = MakeButton("开始转换", true);
            btnStart.Size = new Size(136, 42);
            btnStart.Anchor = AnchorStyles.Top | AnchorStyles.Right;
            btnStart.Location = new Point(card.Width - 244, 14);
            btnStart.Font = new Font("Microsoft YaHei UI", 10.5F, FontStyle.Bold, GraphicsUnit.Point);
            btnStart.Click += btnStart_Click;
            card.Controls.Add(btnStart);

            btnCancel = MakeButton("取消", false);
            btnCancel.Size = new Size(84, 42);
            btnCancel.Anchor = AnchorStyles.Top | AnchorStyles.Right;
            btnCancel.Location = new Point(card.Width - 100, 14);
            btnCancel.Enabled = false;
            btnCancel.Click += btnCancel_Click;
            card.Controls.Add(btnCancel);

            card.Resize += delegate
            {
                int w = Math.Max(100, card.Width - 400);
                barOverall.Width = w;
                lblPercent.Left = Math.Max(78 + w + 8, card.Width - 318);
                lblCurrent.Width = Math.Max(120, card.Width - 290);
            };

            return card;
        }

        private Control BuildLog()
        {
            CardPanel card = new CardPanel();
            card.Dock = DockStyle.Fill;
            card.Margin = new Padding(0, 0, 0, 8);
            card.Padding = new Padding(10, 6, 10, 8);

            Label l = new Label();
            l.Text = "运行日志";
            l.AutoSize = true;
            l.ForeColor = ColorMuted;
            l.BackColor = Color.Transparent;
            l.Font = new Font("Microsoft YaHei UI", 8.5F, FontStyle.Bold, GraphicsUnit.Point);
            l.Location = new Point(10, 4);
            card.Controls.Add(l);

            txtLog = new RichTextBox();
            txtLog.ReadOnly = true;
            txtLog.BorderStyle = BorderStyle.None;
            txtLog.BackColor = Color.FromArgb(15, 23, 42);
            txtLog.ForeColor = Color.FromArgb(203, 213, 225);
            txtLog.Font = new Font("Consolas", 8.5F, FontStyle.Regular, GraphicsUnit.Point);
            txtLog.WordWrap = true;
            txtLog.DetectUrls = false;
            txtLog.ScrollBars = RichTextBoxScrollBars.Vertical;
            txtLog.Margin = new Padding(0);
            txtLog.Location = new Point(10, 22);
            txtLog.Anchor = AnchorStyles.Top | AnchorStyles.Bottom | AnchorStyles.Left | AnchorStyles.Right;
            txtLog.Size = new Size(Math.Max(20, card.Width - 20), Math.Max(20, card.Height - 30));
            card.Controls.Add(txtLog);
            card.Resize += delegate
            {
                txtLog.Size = new Size(Math.Max(20, card.Width - 20), Math.Max(20, card.Height - 30));
            };
            return card;
        }

        private Control BuildFooter()
        {
            Panel p = new GlassPanel();
            p.Dock = DockStyle.Fill;
            p.BackColor = Color.Transparent;

            Label l = new Label();
            l.Dock = DockStyle.Fill;
            l.Text = "绿色版 v2.2  ·  NVIDIA / Intel GPU 已验证  ·  半透明壁纸  ·  不写注册表、不联网";
            l.ForeColor = ColorMuted;
            l.BackColor = Color.Transparent;
            l.Font = new Font("Microsoft YaHei UI", 8F, FontStyle.Regular, GraphicsUnit.Point);
            l.TextAlign = ContentAlignment.MiddleLeft;
            p.Controls.Add(l);

            LinkLabel help = new LinkLabel();
            help.Text = "查看使用说明";
            help.AutoSize = true;
            help.Anchor = AnchorStyles.Top | AnchorStyles.Right;
            help.Font = new Font("Microsoft YaHei UI", 8F, FontStyle.Regular, GraphicsUnit.Point);
            help.LinkColor = ColorAccent;
            help.ActiveLinkColor = ColorAccentLight;
            help.BackColor = Color.Transparent;
            help.LinkBehavior = LinkBehavior.HoverUnderline;
            help.Location = new Point(p.Width - 90, 3);
            help.Click += delegate { OpenReadme(); };
            p.Controls.Add(help);
            help.BringToFront();
            p.Resize += delegate { help.Left = p.Width - help.Width - 2; };
            return p;
        }

        private void OpenReadme()
        {
            string f = Path.Combine(baseDir, "使用说明.txt");
            try
            {
                if (File.Exists(f))
                    Process.Start(new ProcessStartInfo(f) { UseShellExecute = true });
                else
                    MessageBox.Show(this, "没有找到 使用说明.txt。", "提示", MessageBoxButtons.OK, MessageBoxIcon.Information);
            }
            catch (Exception ex)
            {
                MessageBox.Show(this, ex.Message, "无法打开说明", MessageBoxButtons.OK, MessageBoxIcon.Warning);
            }
        }

        private static Label MakeLabel(string text)
        {
            Label l = new Label();
            l.Text = text;
            l.AutoSize = true;
            l.ForeColor = ColorDark;
            l.BackColor = Color.Transparent;
            l.Margin = new Padding(0, 0, 4, 0);
            l.Anchor = AnchorStyles.Left;
            return l;
        }

        private static CheckBox MakeCheck(string text, bool value)
        {
            CheckBox c = new CheckBox();
            c.Text = text;
            c.Checked = value;
            c.AutoSize = false;
            c.ForeColor = ColorDark;
            c.BackColor = Color.Transparent;
            c.Anchor = AnchorStyles.Left;
            return c;
        }

        private static Button MakeButton(string text, bool primary)
        {
            Button b = new Button();
            b.Text = text;
            b.Height = 32;
            b.FlatStyle = FlatStyle.Flat;
            b.FlatAppearance.BorderSize = primary ? 0 : 1;
            b.FlatAppearance.BorderColor = Color.FromArgb(203, 213, 225);
            b.BackColor = primary ? ColorAccent : Color.FromArgb(241, 246, 251);
            b.ForeColor = primary ? Color.White : ColorDark;
            b.Font = new Font("Microsoft YaHei UI", 9F, FontStyle.Bold, GraphicsUnit.Point);
            b.Cursor = Cursors.Hand;
            b.Margin = new Padding(0, 0, 8, 0);
            b.UseVisualStyleBackColor = false;
            b.FlatAppearance.MouseOverBackColor = primary ? ColorAccentLight : Color.FromArgb(203, 213, 225);
            b.FlatAppearance.MouseDownBackColor = primary ? Color.FromArgb(3, 105, 161) : Color.FromArgb(186, 200, 216);
            return b;
        }

        // ================= 添加 / 探测 =================
        private void ShowOpenDialog()
        {
            if (running) return;
            OpenFileDialog f = new OpenFileDialog();
            f.Title = "选择要转换的视频（可多选）";
            f.Multiselect = true;
            f.Filter = "视频文件|*.mp4;*.mov;*.m4v;*.mkv;*.avi;*.flv;*.wmv;*.asf;*.ts;*.mts;*.m2ts;*.webm;*.3gp;*.3g2;*.mpg;*.mpeg;*.vob;*.rm;*.rmvb;*.f4v;*.ogv;*.mxf;*.dat|所有文件|*.*";
            if (f.ShowDialog(this) == DialogResult.OK) AddFiles(f.FileNames);
        }

        public void AddExternalFiles(string[] files, bool autoStart, string outDir)
        {
            if (!string.IsNullOrEmpty(outDir)) txtOutput.Text = outDir;
            AddFiles(files);
            if (autoStart)
            {
                BeginInvoke(new Action(delegate { btnStart.PerformClick(); }));
            }
        }

        private void AddFiles(string[] files)
        {
            if (files == null || files.Length == 0) return;

            List<string> expanded = new List<string>();
            foreach (string f in files)
            {
                try
                {
                    if (Directory.Exists(f))
                    {
                        string[] found = Directory.GetFiles(f, "*.*", SearchOption.TopDirectoryOnly);
                        Array.Sort(found, StringComparer.OrdinalIgnoreCase);
                        expanded.AddRange(found);
                    }
                    else
                    {
                        expanded.Add(f);
                    }
                }
                catch { }
            }

            int added = 0;
            foreach (string raw in expanded)
            {
                string path;
                try { path = Path.GetFullPath(raw); }
                catch { continue; }
                if (!File.Exists(path)) continue;
                if (!VideoExtensions.Contains(Path.GetExtension(path))) continue;
                bool exists = false;
                foreach (Job j in jobs) { if (string.Equals(j.Path, path, StringComparison.OrdinalIgnoreCase)) { exists = true; break; } }
                if (exists) continue;

                Job job = new Job();
                job.Path = path;
                job.Size = new FileInfo(path).Length;
                job.Status = "读取信息…";
                job.Item = new FileRow(new string[] { Path.GetFileName(path), "--", "--", HumanSize(job.Size), job.Status, "" });
                job.Item.Tag = job;
                job.Item.ImageIndex = 0;
                job.Item.UseItemStyleForSubItems = false;
                job.Item.ToolTipText = path;
                job.Item.SubItems[4].ForeColor = ColorAccent;
                jobs.Add(job);
                listFiles.Items.Add(job.Item);
                added++;
                ProbeJob(job);
            }
            UpdateCount();
            if (added > 0)
            {
                Log("已添加 " + added + " 个视频。", ColorMuted);
                lblCurrent.Text = "已添加 " + jobs.Count + " 个视频，点击“开始转换”";
                lblCurrent.ForeColor = ColorMuted;
            }
            else
            {
                Log("没有新增视频（可能已在列表中，或不是支持的格式）。", ColorOrange);
            }
        }

        private void ProbeJob(Job job)
        {
            job.ProbeTask = ProbeJobAsync(job);
        }

        private async Task ProbeJobAsync(Job job)
        {
            VideoInfo info = await Task.Run(() => Probe(job.Path));
            job.Info = info;
            if (info.Error != null)
            {
                job.Status = "读取失败";
                if (job.Item != null) job.Item.SubItems[4].ForeColor = ColorRed;
                Log("无法读取：" + Path.GetFileName(job.Path) + "（" + info.Error + "）", ColorRed);
            }
            else
            {
                job.Status = "等待转换";
            }
            UpdateRow(job);
        }

        private VideoInfo Probe(string path)
        {
            VideoInfo vi = new VideoInfo();
            try
            {
                ProcessStartInfo psi = new ProcessStartInfo();
                psi.FileName = ffmpegPath;
                psi.Arguments = "-hide_banner -nostdin -i " + Quote(path);
                psi.UseShellExecute = false;
                psi.CreateNoWindow = true;
                psi.RedirectStandardOutput = false;
                psi.RedirectStandardError = true;
                psi.StandardErrorEncoding = Encoding.UTF8;
                using (Process p = new Process())
                {
                    p.StartInfo = psi;
                    p.Start();
                    string err = p.StandardError.ReadToEnd();
                    if (!p.WaitForExit(30000))
                    {
                        try { p.Kill(); } catch { }
                        vi.Error = "读取超时";
                        return vi;
                    }
                    ParseProbeText(err, vi);
                }
            }
            catch (Exception ex)
            {
                vi.Error = ex.Message;
            }
            if (vi.Duration <= 0 && vi.Error == null) vi.Error = "无法识别视频时长";
            return vi;
        }

        private static void ParseProbeText(string err, VideoInfo vi)
        {
            Match dm = Regex.Match(err, @"Duration:\s*(\d+):(\d+):(\d+(?:\.\d+)?)");
            if (dm.Success)
            {
                int h = int.Parse(dm.Groups[1].Value, CultureInfo.InvariantCulture);
                int m = int.Parse(dm.Groups[2].Value, CultureInfo.InvariantCulture);
                double s = double.Parse(dm.Groups[3].Value, CultureInfo.InvariantCulture);
                vi.Duration = h * 3600 + m * 60 + s;
            }

            Match vm = Regex.Match(err, @"Stream #\d+:\d+(?:\[[^\]]*\])?(?:\([^\)]*\))?: Video: (.*)");
            if (vm.Success)
            {
                string line = vm.Groups[1].Value;
                vi.VideoLine = line;
                Match dim = Regex.Match(line, @"(\d{2,5})x(\d{2,5})");
                if (dim.Success)
                {
                    vi.Width = int.Parse(dim.Groups[1].Value, CultureInfo.InvariantCulture);
                    vi.Height = int.Parse(dim.Groups[2].Value, CultureInfo.InvariantCulture);
                }
                Match fm = Regex.Match(line, @"([\d.]+)\s+fps");
                if (fm.Success)
                {
                    double f;
                    if (double.TryParse(fm.Groups[1].Value, NumberStyles.Float, CultureInfo.InvariantCulture, out f)) vi.Fps = f;
                }
                if (Regex.IsMatch(line, "smpte2084|arib-std-b67|bt2020", RegexOptions.IgnoreCase)) vi.IsHdr = true;
            }

            vi.HasAudio = Regex.IsMatch(err, @"Stream #\d+:\d+.*?: Audio:");

            Match rm = Regex.Match(err, @"rotation of\s+(-?[\d.]+)\s+degrees", RegexOptions.IgnoreCase);
            if (!rm.Success) rm = Regex.Match(err, @"rotate\s*:\s*(-?\d+)", RegexOptions.IgnoreCase);
            if (rm.Success)
            {
                double r;
                if (double.TryParse(rm.Groups[1].Value, NumberStyles.Float, CultureInfo.InvariantCulture, out r))
                {
                    int rr = (int)Math.Round(Math.Abs(r)) % 360;
                    if (rr == 90 || rr == 270) vi.Rotation = rr;
                }
            }

            if (vi.Width == 0 || vi.Height == 0) vi.Error = "未找到视频画面";
        }

        // ================= 转换主流程 =================
        private async void btnStart_Click(object sender, EventArgs e)
        {
            if (running) return;
            List<Job> todo = new List<Job>();
            foreach (Job j in jobs) if (j.Status != "已完成") todo.Add(j);
            if (todo.Count == 0)
            {
                MessageBox.Show(this, "列表里还没有要转换的视频。", "提示", MessageBoxButtons.OK, MessageBoxIcon.Information);
                return;
            }
            if (!File.Exists(ffmpegPath))
            {
                MessageBox.Show(this, "找不到 ffmpeg.exe。\r\n请把本程序和 ffmpeg.exe 放在同一个文件夹里。",
                    "缺少组件", MessageBoxButtons.OK, MessageBoxIcon.Error);
                return;
            }
            if (slots.Count == 0)
            {
                MessageBox.Show(this,
                    "还没有占位槽，无法转换。\r\n\r\n" +
                    "1. 在 NANO 上录一段 2～3 秒的视频；\r\n" +
                    "2. 连电脑，打开“文件传输：内置存储”里的 DCIM\\DJI_001；\r\n" +
                    "3. 把同名的一对 .LRF + .MP4 复制进本程序的“模板”文件夹；\r\n" +
                    "4. 重启本程序，日志显示“已加载 N 个占位槽”后再开始。\r\n\r\n" +
                    "替换模式是一个占位槽对应一个视频。",
                    "还没有占位槽", MessageBoxButtons.OK, MessageBoxIcon.Warning);
                return;
            }
            if (!File.Exists(pythonPath) || !File.Exists(injectScript) || !File.Exists(patchScript))
            {
                MessageBox.Show(this,
                    "注入组件不完整。\r\n请确认 python\\ 和 工具脚本\\ 两个文件夹都在程序目录下，且没有被杀毒软件隔离。",
                    "缺少组件", MessageBoxButtons.OK, MessageBoxIcon.Error);
                return;
            }
            if (chkCompatMode.Checked)
            {
                int maxIndex = -1;
                int need = 0;
                foreach (Job j in todo)
                {
                    int si = jobs.IndexOf(j);
                    if (si > maxIndex) maxIndex = si;
                    need++;
                }
                if (maxIndex >= slots.Count)
                {
                    MessageBox.Show(this, "占位槽不够。\r\n\r\n" +
                        "当前列表里有 " + need + " 个待转视频，但只加载了 " + slots.Count + " 个占位槽。\r\n" +
                        "替换模式是一个槽对应一个视频，请先在 NANO 上多录几段 2～3 秒的占位视频，\r\n" +
                        "把它们成对的 LRF + MP4 放进程序的“模板”文件夹，然后重启本程序。",
                        "占位槽不足", MessageBoxButtons.OK, MessageBoxIcon.Warning);
                    return;
                }
            }

            string outDir = txtOutput.Text.Trim();
            if (outDir.Length == 0)
            {
                MessageBox.Show(this, "请选择输出目录。", "提示", MessageBoxButtons.OK, MessageBoxIcon.Warning);
                return;
            }
            try
            {
                if (!Directory.Exists(outDir)) Directory.CreateDirectory(outDir);
            }
            catch (Exception ex)
            {
                MessageBox.Show(this, "无法创建输出目录：\r\n" + ex.Message, "错误", MessageBoxButtons.OK, MessageBoxIcon.Error);
                return;
            }

            running = true;
            cancelRequested = false;
            gpuEncoder = null;
            gpuFallbackReported = false;
            if (chkGpu.Checked)
            {
                lblCurrent.Text = "正在检测 GPU 编码器…";
                lblCurrent.ForeColor = ColorAccent;
                try
                {
                    gpuEncoder = await Task.Run(() => DetectGpuEncoder());
                }
                catch (Exception ex)
                {
                    Log("GPU 检测失败：" + ex.Message, ColorOrange);
                    gpuEncoder = null;
                }
                if (gpuEncoder == null)
                {
                    Log("没有检测到可用 GPU 编码器，自动使用 CPU。", ColorOrange);
                    lblGpuStatus.Text = "GPU：未检测到可用显卡，使用 CPU";
                    lblGpuStatus.ForeColor = ColorOrange;
                }
                else
                {
                    Log("GPU 加速已启用：" + GpuName(gpuEncoder) + "（失败会自动回退 CPU）", ColorGreen);
                    lblGpuStatus.Text = "GPU：已启用 " + GpuName(gpuEncoder);
                    lblGpuStatus.ForeColor = ColorGreen;
                }
            }
            else
            {
                Log("GPU 加速未启用，使用 CPU 编码。", ColorMuted);
                lblGpuStatus.Text = "GPU：未启用（默认 CPU，最稳）";
                lblGpuStatus.ForeColor = ColorMuted;
            }
            SetRunningUi(true);
            Log("========== 开始转换，共 " + todo.Count + " 个视频 ==========", Color.FromArgb(125, 211, 252));
            Log("输出目录：" + outDir, ColorMuted);

            int ok = 0;
            int fail = 0;
            try
            {
                for (int i = 0; i < todo.Count; i++)
                {
                    if (cancelRequested) break;
                    Job job = todo[i];
                    lblCurrent.Text = "正在处理 " + (i + 1) + " / " + todo.Count + "：" + Path.GetFileName(job.Path);
                    bool success = await ProcessJob(job, outDir, i + 1);
                    if (success) ok++; else fail++;
                }
            }
            catch (Exception ex)
            {
                Log("发生意外错误：" + ex.Message, ColorRed);
            }
            finally
            {
                running = false;
                currentProcess = null;
                SetRunningUi(false);
                UpdateOverall();
                if (cancelRequested)
                {
                    lblCurrent.Text = "已取消（已完成 " + ok + " 个）";
                    lblCurrent.ForeColor = ColorOrange;
                    Log("用户取消了转换。", ColorOrange);
                }
                else
                {
                    lblCurrent.Text = "转换结束：成功 " + ok + " 个，失败 " + fail + " 个";
                    lblCurrent.ForeColor = fail == 0 ? ColorGreen : ColorOrange;
                    Log("========== 转换结束：成功 " + ok + " 个，失败 " + fail + " 个 ==========",
                        fail == 0 ? ColorGreen : ColorOrange);
                    if (ok > 0 && fail == 0) System.Media.SystemSounds.Asterisk.Play();
                }
            }
        }

        private async Task<bool> ProcessJob(Job job, string outDir, int index)
        {
            if (job.ProbeTask != null)
            {
                try { await job.ProbeTask; } catch { }
            }
            if (job.Info == null || job.Info.Error != null)
            {
                job.Status = "无法读取";
                job.Item.SubItems[4].ForeColor = ColorRed;
                UpdateRow(job);
                return false;
            }

            Slot slot = null;
            string baseName;
            string uid;
            if (chkCompatMode.Checked)
            {
                int si = jobs.IndexOf(job);
                if (si < 0 || si >= slots.Count)
                {
                    job.Status = "占位槽不足";
                    job.Item.SubItems[4].ForeColor = ColorRed;
                    UpdateRow(job);
                    Log("占位槽不足：没有第 " + (si + 1) + " 个槽。请多录几段占位视频并放进 模板 文件夹。", ColorRed);
                    return false;
                }
                slot = slots[si];
                baseName = slot.Base;
                uid = slot.Uid;
            }
            else
            {
                if (slots.Count == 0) return false;
                slot = slots[0];
                baseName = MakeBaseName(outDir, index);
                uid = NewUid();
            }
            job.OutBase = baseName;
            job.LrfPath = Path.Combine(outDir, baseName + ".LRF");
            job.Mp4Path = Path.Combine(outDir, baseName + ".MP4");
            string part = job.LrfPath + ".raw";
            currentPart = part;

            job.Progress = 0;
            job.Status = "准备中";
            job.Item.SubItems[4].ForeColor = ColorAccent;
            UpdateRow(job);
            Log("[" + index + "] " + Path.GetFileName(job.Path) + "  →  " + baseName + ".LRF", Color.FromArgb(186, 230, 253));

            int fps = ChooseFps(job);
            QualityPreset preset = cboQuality.SelectedItem as QualityPreset;
            if (preset == null) preset = Presets[1];

            string filter = BuildFilter(job, preset, fps, chkHdr.Checked && job.Info.IsHdr);
            string enc = gpuEncoder;
            if (!string.IsNullOrEmpty(enc)) Log("  编码器：" + GpuName(enc), ColorMuted);
            string args = BuildArgs(job, filter, part, fps, false, false, enc);
            job.Status = "转换中";
            job.Item.SubItems[4].ForeColor = ColorOrange;
            UpdateRow(job);

            int code = 1;
            try
            {
                code = await RunFfmpegAsync(job, args, part);
            }
            catch (Exception ex)
            {
                Log("启动 ffmpeg 失败：" + ex.Message, ColorRed);
                job.Status = "失败";
                job.Item.SubItems[4].ForeColor = ColorRed;
                UpdateRow(job);
                return false;
            }

            if (cancelRequested)
            {
                TryDelete(part);
                job.Status = "已取消";
                job.Item.SubItems[4].ForeColor = ColorMuted;
                UpdateRow(job);
                return false;
            }

            // GPU 编码失败：自动回退 CPU，不影响任务；并让后续任务直接用 CPU
            if (code != 0 && enc != null)
            {
                Log("GPU 编码失败（exit " + code + "），自动回退 CPU 重试…", ColorOrange);
                LogFfmpegTail(job);
                gpuEncoder = null;
                gpuFallbackReported = true;
                SafeUpdate(delegate
                {
                    lblGpuStatus.Text = "GPU：编码失败，已自动回退 CPU";
                    lblGpuStatus.ForeColor = ColorOrange;
                });
                Log("后续任务将直接使用 CPU，避免重复等待。", ColorMuted);
                enc = null;
                job.Progress = 0;
                job.Status = "GPU 失败，CPU 重试";
                UpdateRow(job);
                string cpuArgs = BuildArgs(job, filter, part, fps, false, false, null);
                try { code = await RunFfmpegAsync(job, cpuArgs, part); }
                catch (Exception ex) { Log("CPU 重试失败：" + ex.Message, ColorRed); code = 1; }
            }

            // 第一次失败：换更宽容的读取参数，并在 HDR 情况下退回普通色彩转换
            if (code != 0)
            {
                Log("第一次转换失败，正在用兼容模式重试…", ColorOrange);
                string filter2 = BuildFilter(job, preset, fps, false);
                string args2 = BuildArgs(job, filter2, part, fps, true, false, enc);
                job.Progress = 0;
                job.Status = "兼容模式重试";
                UpdateRow(job);
                try { code = await RunFfmpegAsync(job, args2, part); }
                catch (Exception ex) { Log("重试失败：" + ex.Message, ColorRed); code = 1; }
            }

            // 第二次失败：去掉音频再试一次（有些冷门音轨会让转码中断）
            if (code != 0 && !cancelRequested)
            {
                Log("仍然失败，尝试去掉音频再转一次…", ColorOrange);
                string filter3 = BuildFilter(job, preset, fps, false);
                string args3 = BuildArgs(job, filter3, part, fps, true, true, enc);
                job.Progress = 0;
                job.Status = "无音频重试";
                UpdateRow(job);
                try { code = await RunFfmpegAsync(job, args3, part); }
                catch (Exception ex) { Log("重试失败：" + ex.Message, ColorRed); code = 1; }
            }

            if (cancelRequested)
            {
                TryDelete(part);
                job.Status = "已取消";
                job.Item.SubItems[4].ForeColor = ColorMuted;
                UpdateRow(job);
                return false;
            }

            if (code != 0)
            {
                TryDelete(part);
                job.Status = "失败";
                job.Item.SubItems[4].ForeColor = ColorRed;
                job.Progress = 0;
                UpdateRow(job);
                Log("转换失败：" + Path.GetFileName(job.Path), ColorRed);
                LogFfmpegTail(job);
                return false;
            }

            try
            {
                if (!File.Exists(part) || new FileInfo(part).Length < 1024)
                {
                    throw new Exception("输出文件为空");
                }
            }
            catch (Exception ex)
            {
                TryDelete(part);
                job.Status = "写入失败";
                job.Item.SubItems[4].ForeColor = ColorRed;
                UpdateRow(job);
                Log("写入临时 LRF 失败：" + ex.Message, ColorRed);
                return false;
            }

            // 关键一步：把 DJI 的 djmd 数据轨、udta/©uid/fsid 注入 LRF
            job.Progress = 98;
            job.Status = "写入 DJI 元数据";
            job.Item.SubItems[4].ForeColor = ColorAccent;
            UpdateRow(job);
            int pc = await RunPythonAsync(injectScript,
                new string[] { part, slot.LrfPath, job.LrfPath, "LRF", uid }, job);
            if (cancelRequested)
            {
                TryDelete(part);
                TryDelete(job.LrfPath);
                job.Status = "已取消";
                job.Item.SubItems[4].ForeColor = ColorMuted;
                UpdateRow(job);
                return false;
            }
            if (pc != 0 || !File.Exists(job.LrfPath) || new FileInfo(job.LrfPath).Length < 1024)
            {
                TryDelete(part);
                TryDelete(job.LrfPath);
                job.Status = "元数据写入失败";
                job.Item.SubItems[4].ForeColor = ColorRed;
                UpdateRow(job);
                Log("写入 DJI 元数据失败（exit " + pc + "）。", ColorRed);
                return false;
            }
            TryDelete(part);

            // 配套 MP4 必须用原厂 HEVC MP4 做引导；新增模式还要改它的 ©uid/fsid
            job.Status = "生成配套 MP4";
            job.Item.SubItems[4].ForeColor = ColorAccent;
            UpdateRow(job);
            try
            {
                await Task.Run(delegate { File.Copy(slot.Mp4Path, job.Mp4Path, true); });
                if (!chkCompatMode.Checked)
                {
                    int mc = await RunPythonAsync(patchScript,
                        new string[] { job.Mp4Path, baseName, uid }, job);
                    if (mc != 0)
                    {
                        Log("配套 MP4 的 ©uid/fsid 写入失败（exit " + mc + "）。", ColorRed);
                    }
                }
                Log("已生成配套 MP4（原厂 HEVC 引导文件）：" + Path.GetFileName(job.Mp4Path), ColorMuted);
            }
            catch (Exception ex)
            {
                Log("生成配套 MP4 失败：" + ex.Message, ColorRed);
                job.Status = "MP4 写入失败";
                job.Item.SubItems[4].ForeColor = ColorRed;
                UpdateRow(job);
                return false;
            }

            job.Progress = 100;
            job.Status = "已完成";
            job.Item.SubItems[4].ForeColor = ColorGreen;
            job.Item.SubItems[5].Text = "100%";
            UpdateRow(job);
            UpdateOverall();
            Log("完成：" + job.OutBase + ".LRF + " + job.OutBase + ".MP4",
                Color.FromArgb(134, 239, 172));
            return true;
        }

        private int ChooseFps(Job job)
        {
            if (!chkKeepFps.Checked) return 30;
            double f = job.Info.Fps;
            if (f >= 23.0 && f <= 26.0) return (int)Math.Round(f);
            if (f > 26.0 && f <= 31.0) return 30;
            if (f > 31.0) return 30;
            return 30;
        }

        private string BuildFilter(Job job, QualityPreset preset, int fps, bool tonemap)
        {
            string scale = "scale=" + preset.Width + ":" + preset.Height +
                           ":force_original_aspect_ratio=decrease:force_divisible_by=2:flags=bicubic";
            string fpsPart = ",fps=" + fps.ToString(CultureInfo.InvariantCulture);
            if (tonemap)
            {
                return "zscale=t=linear:npl=100,format=gbrpf32le," + scale +
                       ",zscale=p=bt709,tonemap=tonemap=hable:desat=0,zscale=t=bt709:m=bt709:r=tv" +
                       ",setsar=1,format=yuv420p" + fpsPart;
            }
            return scale + ",setsar=1,format=yuv420p" + fpsPart;
        }

        private string BuildArgs(Job job, string filter, string output, int fps, bool tolerant, bool noAudio, string encoder)
        {
            List<string> a = new List<string>();
            a.Add("-hide_banner");
            a.Add("-nostdin");
            a.Add("-y");
            if (tolerant)
            {
                a.Add("-err_detect"); a.Add("ignore_err");
                a.Add("-fflags"); a.Add("+genpts");
                a.Add("-analyzeduration"); a.Add("100M");
                a.Add("-probesize"); a.Add("100M");
            }
            a.Add("-i"); a.Add(job.Path);
            a.Add("-map"); a.Add("0:v:0");
            if (!noAudio) { a.Add("-map"); a.Add("0:a:0?"); }
            a.Add("-vf"); a.Add(filter);

            QualityPreset preset = cboQuality.SelectedItem as QualityPreset;
            if (preset == null) preset = Presets[1];
            string crf = preset.Crf.ToString(CultureInfo.InvariantCulture);
            string target = preset.TargetRate;
            string buf = DoubleRate(preset.MaxRate);
            string fpsStr = fps.ToString(CultureInfo.InvariantCulture);

            if (encoder == "h264_nvenc" || encoder == "h264_amf" || encoder == "h264_qsv")
            {
                AddGpuEncoderArgs(a, encoder, target, preset.MaxRate, buf, fpsStr);
            }
            else
            {
                a.Add("-c:v");
                a.Add("libx264");
                a.Add("-preset"); a.Add("veryfast");
                a.Add("-crf"); a.Add(crf);
                a.Add("-maxrate"); a.Add(preset.MaxRate);
                a.Add("-bufsize"); a.Add(buf);
                a.Add("-profile:v"); a.Add("high");
                a.Add("-level:v"); a.Add("5.2");
                a.Add("-bf"); a.Add("0");
                a.Add("-refs"); a.Add("1");
                a.Add("-g"); a.Add(fpsStr);
                a.Add("-keyint_min"); a.Add(fpsStr);
                a.Add("-sc_threshold"); a.Add("0");
                a.Add("-pix_fmt"); a.Add("yuv420p");
            }

            a.Add("-color_primaries"); a.Add("bt709");
            a.Add("-color_trc"); a.Add("bt709");
            a.Add("-colorspace"); a.Add("bt709");
            a.Add("-color_range"); a.Add("tv");
            if (!noAudio)
            {
                a.Add("-c:a"); a.Add("aac");
                a.Add("-b:a"); a.Add("128k");
                a.Add("-ar"); a.Add("48000");
                a.Add("-ac"); a.Add("2");
            }
            a.Add("-map_metadata"); a.Add("-1");
            a.Add("-map_chapters"); a.Add("-1");
            a.Add("-max_muxing_queue_size"); a.Add("1024");
            a.Add("-progress"); a.Add("pipe:1");
            a.Add("-nostats");
            a.Add("-f"); a.Add("mp4");
            a.Add(output);
            return JoinArgs(a);
        }

        private static string DoubleRate(string maxRate)
        {
            string n = maxRate.TrimEnd('M', 'm', 'K', 'k');
            double v;
            if (double.TryParse(n, NumberStyles.Float, CultureInfo.InvariantCulture, out v)) return (v * 2).ToString(CultureInfo.InvariantCulture) + "M";
            return maxRate;
        }

        private async Task<int> RunPythonAsync(string script, string[] args, Job job)
        {
            if (!File.Exists(pythonPath) || !File.Exists(script))
            {
                Log("缺少 python.exe 或注入脚本：" + script, ColorRed);
                return -1;
            }
            List<string> all = new List<string>();
            all.Add(script);
            all.AddRange(args);
            Process p = new Process();
            ProcessStartInfo psi = new ProcessStartInfo();
            psi.FileName = pythonPath;
            psi.Arguments = JoinArgs(all);
            psi.UseShellExecute = false;
            psi.CreateNoWindow = true;
            psi.RedirectStandardOutput = true;
            psi.RedirectStandardError = true;
            psi.StandardOutputEncoding = Encoding.UTF8;
            psi.StandardErrorEncoding = Encoding.UTF8;
            try
            {
                psi.EnvironmentVariables["PYTHONIOENCODING"] = "utf-8";
                psi.EnvironmentVariables["PYTHONUTF8"] = "1";
            }
            catch { }
            p.StartInfo = psi;
            StringBuilder so = new StringBuilder();
            StringBuilder se = new StringBuilder();
            p.OutputDataReceived += delegate(object sender, DataReceivedEventArgs e)
            {
                if (e.Data != null) so.AppendLine(e.Data);
            };
            p.ErrorDataReceived += delegate(object sender, DataReceivedEventArgs e)
            {
                if (e.Data != null) se.AppendLine(e.Data);
            };
            p.Start();
            currentProcess = p;
            p.BeginOutputReadLine();
            p.BeginErrorReadLine();
            await Task.Run(delegate { p.WaitForExit(); });
            try { p.WaitForExit(); } catch { }
            int code = p.ExitCode;
            if (currentProcess == p) currentProcess = null;
            try { p.Dispose(); } catch { }

            string stdout = so.ToString().Trim();
            if (stdout.Length > 0)
            {
                foreach (string line in stdout.Split(new char[] { '\r', '\n' }, StringSplitOptions.RemoveEmptyEntries))
                    Log("  " + line, ColorMuted);
            }
            if (code != 0)
            {
                string err = se.ToString().Trim();
                if (err.Length > 0)
                {
                    string[] lines = err.Split(new char[] { '\r', '\n' }, StringSplitOptions.RemoveEmptyEntries);
                    int start = Math.Max(0, lines.Length - 8);
                    for (int i = start; i < lines.Length; i++) Log("  python: " + lines[i], Color.FromArgb(252, 165, 165));
                }
            }
            return code;
        }

        private async Task<int> RunFfmpegAsync(Job job, string args, string part)
        {
            TryDelete(part);
            Process p = new Process();
            ProcessStartInfo psi = new ProcessStartInfo();
            psi.FileName = ffmpegPath;
            psi.Arguments = args;
            psi.UseShellExecute = false;
            psi.CreateNoWindow = true;
            psi.RedirectStandardOutput = true;
            psi.RedirectStandardError = true;
            psi.StandardOutputEncoding = Encoding.UTF8;
            psi.StandardErrorEncoding = Encoding.UTF8;
            p.StartInfo = psi;
            p.EnableRaisingEvents = true;

            p.OutputDataReceived += delegate(object sender, DataReceivedEventArgs e)
            {
                if (e.Data == null) return;
                ParseProgress(job, e.Data);
            };
            p.ErrorDataReceived += delegate(object sender, DataReceivedEventArgs e)
            {
                if (e.Data == null) return;
                string line = e.Data.Trim();
                if (line.Length == 0) return;
                if (job.ErrorLines.Count >= 50) job.ErrorLines.RemoveAt(0);
                job.ErrorLines.Add(line);
            };

            p.Start();
            currentProcess = p;
            p.BeginOutputReadLine();
            p.BeginErrorReadLine();
            await Task.Run(delegate { p.WaitForExit(); });
            try { p.WaitForExit(); } catch { }
            int code = p.ExitCode;
            if (currentProcess == p) currentProcess = null;
            try { p.Dispose(); } catch { }
            return code;
        }

        private void ParseProgress(Job job, string line)
        {
            double pct = -1;
            if (line.StartsWith("out_time_us=", StringComparison.Ordinal))
            {
                long us;
                if (long.TryParse(line.Substring(12), NumberStyles.Integer, CultureInfo.InvariantCulture, out us) && job.Info != null && job.Info.Duration > 0)
                {
                    pct = us / 1000000.0 / job.Info.Duration * 100.0;
                }
            }
            else if (line.StartsWith("out_time_ms=", StringComparison.Ordinal))
            {
                long us;
                if (long.TryParse(line.Substring(12), NumberStyles.Integer, CultureInfo.InvariantCulture, out us) && job.Info != null && job.Info.Duration > 0)
                {
                    pct = us / 1000000.0 / job.Info.Duration * 100.0;
                }
            }
            else if (line.StartsWith("speed=", StringComparison.Ordinal))
            {
                job.Speed = line.Substring(6).Trim();
            }
            else if (line == "progress=end")
            {
                pct = 100;
            }

            if (pct >= 0)
            {
                if (pct > 99.5) pct = 99.5;
                int ip = (int)Math.Round(pct);
                if (ip > job.Progress) job.Progress = ip;
                DateTime now = DateTime.Now;
                if ((now - job.LastUi).TotalMilliseconds > 120 || pct >= 99.5)
                {
                    job.LastUi = now;
                    SafeUpdate(delegate
                    {
                        UpdateRow(job);
                        UpdateOverall();
                    });
                }
            }
        }

        private void LogFfmpegTail(Job job)
        {
            if (job.ErrorLines.Count == 0) return;
            int start = Math.Max(0, job.ErrorLines.Count - 8);
            for (int i = start; i < job.ErrorLines.Count; i++)
            {
                Log("  ffmpeg: " + job.ErrorLines[i], Color.FromArgb(252, 165, 165));
            }
        }

        private void SafeUpdate(Action action)
        {
            if (IsDisposed || !IsHandleCreated) return;
            try
            {
                if (InvokeRequired) BeginInvoke(action);
                else action();
            }
            catch { }
        }

        private string MakeBaseName(string outDir, int index)
        {
            string custom = txtName.Text.Trim();
            string b;
            if (custom.Length > 0)
            {
                b = SanitizeName(custom);
                if (jobs.Count > 1 && index > 1) b = b + "_" + index.ToString(CultureInfo.InvariantCulture);
            }
            else
            {
                b = "DJI_" + DateTime.Now.ToString("yyyyMMddHHmmss") + "_" + index.ToString("D4") + "_D";
            }

            if (chkCompatMode.Checked) return b;

            string candidate = b;
            int n = 2;
            while (File.Exists(Path.Combine(outDir, candidate + ".LRF")) ||
                   File.Exists(Path.Combine(outDir, candidate + ".MP4")) ||
                   File.Exists(Path.Combine(outDir, candidate + ".LRF.part")))
            {
                candidate = b + "_" + n.ToString(CultureInfo.InvariantCulture);
                n++;
                if (n > 999) break;
            }
            return candidate;
        }

        private static string SanitizeName(string s)
        {
            char[] invalid = Path.GetInvalidFileNameChars();
            StringBuilder sb = new StringBuilder(s.Length);
            foreach (char c in s)
            {
                bool bad = false;
                foreach (char ic in invalid) if (c == ic) { bad = true; break; }
                sb.Append(bad ? '_' : c);
            }
            string r = sb.ToString().Trim().TrimEnd('.');
            if (r.Length == 0) r = "NANO_LRF";
            if (r.Length > 120) r = r.Substring(0, 120);
            return r;
        }

        private void btnCancel_Click(object sender, EventArgs e)
        {
            if (!running) return;
            cancelRequested = true;
            lblCurrent.Text = "正在取消…";
            lblCurrent.ForeColor = ColorOrange;
            Log("正在取消当前转换…", ColorOrange);
            try
            {
                if (currentProcess != null && !currentProcess.HasExited) currentProcess.Kill();
            }
            catch { }
        }

        // ================= 列表操作 =================
        private void RemoveSelected()
        {
            if (running) return;
            foreach (FileRow it in new List<FileRow>(SelectedItems()))
            {
                Job j = it.Tag as Job;
                if (j != null) jobs.Remove(j);
                listFiles.Items.Remove(it);
            }
            UpdateCount();
            UpdateOverall();
            if (jobs.Count == 0)
            {
                lblCurrent.Text = "等待添加视频";
                lblCurrent.ForeColor = ColorMuted;
            }
            else
            {
                lblCurrent.Text = "已添加 " + jobs.Count + " 个视频，点击“开始转换”";
                lblCurrent.ForeColor = ColorMuted;
            }
        }

        private List<FileRow> SelectedItems()
        {
            List<FileRow> r = new List<FileRow>();
            foreach (FileRow it in listFiles.SelectedItems) r.Add(it);
            return r;
        }

        private void ClearList()
        {
            if (running) return;
            if (jobs.Count == 0) return;
            if (MessageBox.Show(this, "清空列表里的所有视频？（不会删除源文件）", "确认",
                MessageBoxButtons.OKCancel, MessageBoxIcon.Question) != DialogResult.OK) return;
            jobs.Clear();
            listFiles.Items.Clear();
            UpdateCount();
            UpdateOverall();
            lblCurrent.Text = "等待添加视频";
            lblCurrent.ForeColor = ColorMuted;
        }

        private void UpdateRow(Job job)
        {
            if (job == null || job.Item == null) return;
            if (job.Info != null && job.Info.Error == null)
            {
                job.Item.SubItems[1].Text = FormatDuration(job.Info.Duration);
                string res = job.Info.Width + "×" + job.Info.Height;
                if (job.Info.Rotation == 90 || job.Info.Rotation == 270) res = job.Info.Height + "×" + job.Info.Width;
                if (job.Info.IsHdr) res += " HDR";
                job.Item.SubItems[2].Text = res;
            }
            else if (job.Info != null && job.Info.Error != null)
            {
                job.Item.SubItems[1].Text = "--";
                job.Item.SubItems[2].Text = "--";
            }
            job.Item.SubItems[3].Text = HumanSize(job.Size);
            job.Item.SubItems[4].Text = job.Status;
            job.Item.SubItems[5].Text = job.Progress > 0 ? job.Progress + "%" : "";
            if (listFiles != null) listFiles.Invalidate();
        }

        private void UpdateOverall()
        {
            if (jobs.Count == 0)
            {
                barOverall.Value = 0;
                lblPercent.Text = "0%";
                return;
            }
            double sum = 0;
            foreach (Job j in jobs) sum += (j.Status == "已完成") ? 100 : j.Progress;
            int v = (int)Math.Round(sum / jobs.Count);
            if (v < 0) v = 0;
            if (v > 100) v = 100;
            barOverall.Value = v;
            lblPercent.Text = v + "%";
        }

        private void UpdateCount()
        {
        }

        private void SetRunningUi(bool run)
        {
            btnStart.Enabled = !run;
            btnAdd.Enabled = !run;
            btnRemove.Enabled = !run;
            btnClear.Enabled = !run;
            cboQuality.Enabled = !run;
            txtOutput.Enabled = !run;
            txtName.Enabled = !run;
            chkKeepFps.Enabled = !run;
            chkHdr.Enabled = !run;
            chkGpu.Enabled = !run;
            btnCancel.Enabled = run;
            btnStart.Text = run ? "转换中…" : "开始转换";
            if (run) KeepAwake(true);
            else KeepAwake(false);
        }

        private void OpenOutputFolder()
        {
            string dir = txtOutput.Text.Trim();
            if (dir.Length == 0) return;
            try
            {
                if (!Directory.Exists(dir)) Directory.CreateDirectory(dir);
                Process.Start("explorer.exe", "\"" + dir + "\"");
            }
            catch (Exception ex)
            {
                MessageBox.Show(this, "无法打开文件夹：\r\n" + ex.Message, "提示", MessageBoxButtons.OK, MessageBoxIcon.Warning);
            }
        }

        // ================= 拖放 =================
        private void OnDragEnter(object sender, DragEventArgs e)
        {
            if (running) return;
            if (e.Data.GetDataPresent(DataFormats.FileDrop))
            {
                string[] files = e.Data.GetData(DataFormats.FileDrop) as string[];
                if (files != null && files.Length > 0 && HasVideo(files))
                {
                    e.Effect = DragDropEffects.Copy;
                    if (dropZone != null) dropZone.Highlight = true;
                    return;
                }
            }
            e.Effect = DragDropEffects.None;
        }

        private void OnDragLeave(object sender, EventArgs e)
        {
            if (dropZone != null) dropZone.Highlight = false;
        }

        private void OnDragDrop(object sender, DragEventArgs e)
        {
            if (dropZone != null) dropZone.Highlight = false;
            if (running) return;
            string[] files = e.Data.GetData(DataFormats.FileDrop) as string[];
            if (files != null) AddFiles(files);
        }

        private static bool HasVideo(string[] files)
        {
            foreach (string f in files)
            {
                if (Directory.Exists(f)) return true;
                if (VideoExtensions.Contains(Path.GetExtension(f))) return true;
            }
            return false;
        }

        // ================= 设置保存 =================
        private string SettingsPath { get { return Path.Combine(baseDir, "设置.ini"); } }

        private void LoadSettings()
        {
            try
            {
                if (!File.Exists(SettingsPath)) return;
                foreach (string raw in File.ReadAllLines(SettingsPath, Encoding.UTF8))
                {
                    string line = raw.Trim();
                    if (line.Length == 0 || line.StartsWith("#")) continue;
                    int eq = line.IndexOf('=');
                    if (eq <= 0) continue;
                    string k = line.Substring(0, eq).Trim();
                    string v = line.Substring(eq + 1).Trim();
                    if (k == "output" && v.Length > 0)
                    {
                        string full = Path.IsPathRooted(v) ? v : Path.Combine(baseDir, v);
                        if (Directory.Exists(full)) txtOutput.Text = full;
                    }
                    else if (k == "quality")
                    {
                        int q;
                        if (int.TryParse(v, out q) && q >= 0 && q < cboQuality.Items.Count) cboQuality.SelectedIndex = q;
                    }
                    else if (k == "companion") chkCompanion.Checked = v == "1";
                    else if (k == "keepfps") chkKeepFps.Checked = v == "1";
                    else if (k == "hdr") chkHdr.Checked = v == "1";
                    else if (k == "gpu") chkGpu.Checked = v == "1";
                    else if (k == "compat") chkCompatMode.Checked = v == "1";
                }
            }
            catch { }
        }

        private void SaveSettings()
        {
            try
            {
                StringBuilder sb = new StringBuilder();
                sb.AppendLine("# DJI NANO LRF 转换器设置（可删除，程序会自动重建）");
                string outValue = txtOutput.Text.Trim();
                try
                {
                    string full = Path.GetFullPath(outValue);
                    string root = baseDir.TrimEnd(Path.DirectorySeparatorChar) + Path.DirectorySeparatorChar;
                    if (full.StartsWith(root, StringComparison.OrdinalIgnoreCase))
                        outValue = full.Substring(root.Length);
                    else
                        outValue = full;
                }
                catch { }
                sb.AppendLine("output=" + outValue);
                sb.AppendLine("quality=" + cboQuality.SelectedIndex.ToString(CultureInfo.InvariantCulture));
                sb.AppendLine("companion=" + (chkCompanion.Checked ? "1" : "0"));
                sb.AppendLine("keepfps=" + (chkKeepFps.Checked ? "1" : "0"));
                sb.AppendLine("hdr=" + (chkHdr.Checked ? "1" : "0"));
                sb.AppendLine("gpu=" + (chkGpu.Checked ? "1" : "0"));
                sb.AppendLine("compat=" + (chkCompatMode.Checked ? "1" : "0"));
                File.WriteAllText(SettingsPath, sb.ToString(), new UTF8Encoding(true));
            }
            catch { }
        }

        private void OnFormClosing(object sender, FormClosingEventArgs e)
        {
            if (running)
            {
                if (MessageBox.Show(this, "正在转换，确定要退出吗？\r\n退出会中断当前转换。", "确认退出",
                    MessageBoxButtons.OKCancel, MessageBoxIcon.Warning) != DialogResult.OK)
                {
                    e.Cancel = true;
                    return;
                }
                cancelRequested = true;
                try { if (currentProcess != null && !currentProcess.HasExited) currentProcess.Kill(); } catch { }
                TryDelete(currentPart);
            }
            SaveSettings();
        }

        // ================= 日志 =================
        private void Log(string msg, Color color)
        {
            if (txtLog == null || txtLog.IsDisposed) return;
            if (txtLog.InvokeRequired)
            {
                try { txtLog.BeginInvoke(new Action<string, Color>(Log), msg, color); } catch { }
                return;
            }
            try
            {
                if (txtLog.TextLength > 300000) txtLog.Clear();
                txtLog.SelectionStart = txtLog.TextLength;
                txtLog.SelectionColor = Color.FromArgb(100, 116, 139);
                txtLog.AppendText("[" + DateTime.Now.ToString("HH:mm:ss") + "] ");
                txtLog.SelectionColor = color;
                txtLog.AppendText(msg + "\r\n");
                txtLog.SelectionColor = txtLog.ForeColor;
                txtLog.ScrollToCaret();
            }
            catch { }
        }

        // ================= 工具方法 =================
        private static string Quote(string s)
        {
            return "\"" + s + "\"";
        }

        private static string JoinArgs(List<string> args)
        {
            StringBuilder sb = new StringBuilder();
            foreach (string a in args)
            {
                if (sb.Length > 0) sb.Append(' ');
                if (a.IndexOf(' ') >= 0 || a.IndexOf('"') >= 0 || a.IndexOf('\\') >= 0 || a.IndexOf('\t') >= 0 ||
                    a.IndexOf(',') >= 0 || a.IndexOf(';') >= 0 || a.IndexOf('=') >= 0 || a.IndexOf(':') >= 0 || a.IndexOf('[') >= 0)
                {
                    sb.Append('"');
                    sb.Append(a.Replace("\"", "\\\""));
                    sb.Append('"');
                }
                else
                {
                    sb.Append(a);
                }
            }
            return sb.ToString();
        }

        private static void TryDelete(string path)
        {
            try { if (!string.IsNullOrEmpty(path) && File.Exists(path)) File.Delete(path); } catch { }
        }

        private static string HumanSize(long bytes)
        {
            if (bytes < 1024) return bytes + " B";
            double kb = bytes / 1024.0;
            if (kb < 1024) return kb.ToString("0.0", CultureInfo.InvariantCulture) + " KB";
            double mb = kb / 1024.0;
            if (mb < 1024) return mb.ToString("0.0", CultureInfo.InvariantCulture) + " MB";
            return (mb / 1024.0).ToString("0.00", CultureInfo.InvariantCulture) + " GB";
        }

        private static string FormatDuration(double seconds)
        {
            if (seconds <= 0) return "--";
            long total = (long)Math.Round(seconds);
            long h = total / 3600;
            long m = (total % 3600) / 60;
            long s = total % 60;
            if (h > 0) return h.ToString("D2") + ":" + m.ToString("D2") + ":" + s.ToString("D2");
            return m.ToString("D2") + ":" + s.ToString("D2");
        }

        [DllImport("kernel32.dll")]
        private static extern uint SetThreadExecutionState(uint esFlags);

        private static void KeepAwake(bool on)
        {
            try
            {
                if (on) SetThreadExecutionState(0x80000000u | 0x00000001u);
                else SetThreadExecutionState(0x80000000u);
            }
            catch { }
        }

        // ================= 数据结构 =================
        private class Slot
        {
            public string Base;
            public string Uid;
            public string LrfPath;
            public string Mp4Path;
        }

        private class Job
        {
            public string Path;
            public long Size;
            public VideoInfo Info;
            public string Status = "等待转换";
            public int Progress;
            public string OutBase;
            public string LrfPath;
            public string Mp4Path;
            public FileRow Item;
            public DateTime LastUi = DateTime.MinValue;
            public string Speed = "";
            public Task ProbeTask;
            public List<string> ErrorLines = new List<string>();
        }

        private class VideoInfo
        {
            public double Duration;
            public int Width;
            public int Height;
            public double Fps;
            public bool HasAudio;
            public bool IsHdr;
            public int Rotation;
            public string VideoLine = "";
            public string Error;
        }

        private class QualityPreset
        {
            public readonly string Name;
            public readonly int Width;
            public readonly int Height;
            public readonly int Crf;
            public readonly string MaxRate;
            public readonly string TargetRate;
            public readonly string Level;

            public QualityPreset(string name, int w, int h, int crf, string maxRate, string targetRate, string level)
            {
                Name = name;
                Width = w;
                Height = h;
                Crf = crf;
                MaxRate = maxRate;
                TargetRate = targetRate;
                Level = level;
            }

            public override string ToString() { return Name; }
        }
    }

    internal class FileCell
    {
        public string Text;
        public Color ForeColor;

        public FileCell(string text)
        {
            Text = text;
            ForeColor = Color.Empty;
        }
    }

    internal class FileRow
    {
        public readonly FileCell[] SubItems;
        public object Tag;
        public int ImageIndex;
        public bool UseItemStyleForSubItems;
        public string ToolTipText;
        public bool Selected;

        public FileRow(string[] values)
        {
            SubItems = new FileCell[values.Length];
            for (int i = 0; i < values.Length; i++) SubItems[i] = new FileCell(values[i]);
        }
    }

    internal class FileRowCollection : IEnumerable<FileRow>
    {
        private readonly GlassList owner;

        public FileRowCollection(GlassList owner)
        {
            this.owner = owner;
        }

        public int Count { get { return owner.RowCount; } }

        public void Add(FileRow row) { owner.AddRow(row); }
        public void Remove(FileRow row) { owner.RemoveRow(row); }
        public void Clear() { owner.ClearRows(); }

        public IEnumerator<FileRow> GetEnumerator() { return owner.GetRows().GetEnumerator(); }
        IEnumerator IEnumerable.GetEnumerator() { return GetEnumerator(); }
    }

    // 自绘半透明列表：原生 ListView 不支持半透明背景，这里用一个轻量控件代替
    internal class GlassList : Control
    {
        private readonly List<FileRow> rows = new List<FileRow>();
        private Font headerFont;
        private int firstRow;
        private int hoverRow = -1;
        private int anchorRow = -1;
        private bool scrollDragging;
        private int scrollDragY;
        private int scrollDragFirst;

        private const int Pad = 14;
        private const int ScrollWidth = 14;
        private const int FixedSum = 82 + 132 + 82 + 112 + 70;

        public FileRowCollection Items { get; private set; }

        public GlassList()
        {
            SetStyle(ControlStyles.SupportsTransparentBackColor | ControlStyles.OptimizedDoubleBuffer |
                     ControlStyles.AllPaintingInWmPaint | ControlStyles.UserPaint | ControlStyles.ResizeRedraw, true);
            BackColor = Color.Transparent;
            Font = new Font("Microsoft YaHei UI", 9F, FontStyle.Regular, GraphicsUnit.Point);
            headerFont = new Font(Font, FontStyle.Bold);
            TabStop = true;
            Items = new FileRowCollection(this);
        }

        public int RowCount { get { return rows.Count; } }
        internal List<FileRow> GetRows() { return rows; }

        public List<FileRow> SelectedItems
        {
            get
            {
                List<FileRow> r = new List<FileRow>();
                foreach (FileRow row in rows) if (row.Selected) r.Add(row);
                return r;
            }
        }

        private int RowHeight
        {
            get { return Math.Max(30, (int)Math.Round(Font.Height * 2.05)); }
        }

        private int HeaderHeight
        {
            get { return RowHeight + 5; }
        }

        private int VisibleRows
        {
            get
            {
                int h = Height - HeaderHeight - 4;
                return Math.Max(1, h / RowHeight);
            }
        }

        private bool NeedScroll
        {
            get { return rows.Count > VisibleRows; }
        }

        internal void AddRow(FileRow row)
        {
            rows.Add(row);
            LayoutScroll();
            Invalidate();
        }

        internal void RemoveRow(FileRow row)
        {
            rows.Remove(row);
            int maxFirst = Math.Max(0, rows.Count - VisibleRows);
            if (firstRow > maxFirst) firstRow = maxFirst;
            LayoutScroll();
            Invalidate();
        }

        internal void ClearRows()
        {
            rows.Clear();
            firstRow = 0;
            hoverRow = -1;
            anchorRow = -1;
            LayoutScroll();
            Invalidate();
        }

        private void LayoutScroll()
        {
            int maxFirst = Math.Max(0, rows.Count - VisibleRows);
            if (firstRow > maxFirst) firstRow = maxFirst;
            if (firstRow < 0) firstRow = 0;
        }

        private void SetFirstRow(int value)
        {
            int maxFirst = Math.Max(0, rows.Count - VisibleRows);
            if (value < 0) value = 0;
            if (value > maxFirst) value = maxFirst;
            if (value == firstRow) return;
            firstRow = value;
            Invalidate();
        }

        protected override void OnFontChanged(EventArgs e)
        {
            base.OnFontChanged(e);
            if (headerFont != null) headerFont.Dispose();
            headerFont = new Font(Font, FontStyle.Bold);
            LayoutScroll();
            Invalidate();
        }

        protected override void OnResize(EventArgs e)
        {
            base.OnResize(e);
            LayoutScroll();
            Invalidate();
        }

        protected override void OnHandleCreated(EventArgs e)
        {
            base.OnHandleCreated(e);
            LayoutScroll();
        }

        protected override void Dispose(bool disposing)
        {
            if (disposing && headerFont != null)
            {
                headerFont.Dispose();
                headerFont = null;
            }
            base.Dispose(disposing);
        }

        private int[] BuildWidths()
        {
            int content = Width - Pad * 2 - (NeedScroll ? ScrollWidth : 0) - 2;
            int name = content - FixedSum;
            if (name < 150) name = 150;
            return new int[] { name, 82, 132, 82, 112, 70 };
        }

        private int[] BuildXs(int[] widths)
        {
            int[] xs = new int[widths.Length];
            int x = Pad;
            for (int i = 0; i < widths.Length; i++)
            {
                xs[i] = x;
                x += widths[i];
            }
            return xs;
        }

        protected override void OnPaint(PaintEventArgs e)
        {
            e.Graphics.SmoothingMode = SmoothingMode.AntiAlias;
            Rectangle all = new Rectangle(0, 0, Width - 1, Height - 1);
            if (all.Width <= 0 || all.Height <= 0) return;

            using (GraphicsPath path = UiGfx.RoundedRect(all, 12))
            {
                using (LinearGradientBrush b = new LinearGradientBrush(
                    new Rectangle(0, 0, Math.Max(1, Width), Math.Max(1, Height)),
                    Color.FromArgb(172, 255, 255, 255), Color.FromArgb(150, 248, 252, 255),
                    LinearGradientMode.Vertical))
                {
                    e.Graphics.FillPath(b, path);
                }
                using (Pen pen = new Pen(Color.FromArgb(150, 255, 255, 255), 1f))
                {
                    e.Graphics.DrawPath(pen, path);
                }
                using (Pen edge = new Pen(Color.FromArgb(90, 148, 163, 184), 1f))
                {
                    e.Graphics.DrawPath(edge, path);
                }
            }

            int hh = HeaderHeight;
            Rectangle header = new Rectangle(1, 1, Width - 2, hh - 1);
            using (GraphicsPath hp = UiGfx.RoundedRect(new Rectangle(0, 0, Width - 1, hh + 10), 12))
            {
                GraphicsState st = e.Graphics.Save();
                e.Graphics.SetClip(hp);
                using (SolidBrush hb = new SolidBrush(Color.FromArgb(58, 255, 255, 255)))
                {
                    e.Graphics.FillRectangle(hb, header);
                }
                e.Graphics.Restore(st);
            }
            using (Pen line = new Pen(Color.FromArgb(70, 148, 163, 184), 1f))
            {
                e.Graphics.DrawLine(line, 1, hh, Width - 2, hh);
            }

            string[] headers = new string[] { "文件名", "时长", "画面", "大小", "状态", "进度" };
            int[] widths = BuildWidths();
            int[] xs = BuildXs(widths);
            for (int i = 0; i < headers.Length; i++)
            {
                Rectangle r = new Rectangle(xs[i] + 4, 0, Math.Max(10, widths[i] - 8), hh);
                TextRenderer.DrawText(e.Graphics, headers[i], headerFont, r, Color.FromArgb(71, 85, 105),
                    TextFormatFlags.Left | TextFormatFlags.VerticalCenter | TextFormatFlags.EndEllipsis |
                    TextFormatFlags.NoPrefix);
            }

            if (rows.Count == 0)
            {
                Rectangle empty = new Rectangle(Pad, hh, Math.Max(10, Width - Pad * 2), Math.Max(10, Height - hh - 4));
                TextRenderer.DrawText(e.Graphics, "把视频拖到这里，列表会显示在这里", Font, empty,
                    Color.FromArgb(120, 100, 116, 139),
                    TextFormatFlags.HorizontalCenter | TextFormatFlags.VerticalCenter | TextFormatFlags.EndEllipsis |
                    TextFormatFlags.NoPrefix);
                return;
            }

            int rh = RowHeight;
            int contentRight = Width - 2 - (NeedScroll ? ScrollWidth : 0);
            GraphicsState state = e.Graphics.Save();
            e.Graphics.SetClip(new Rectangle(1, hh + 1, Width - 2, Math.Max(1, Height - hh - 2)));

            int visible = VisibleRows;
            int end = Math.Min(rows.Count, firstRow + visible + 1);
            for (int i = firstRow; i < end; i++)
            {
                int y = hh + 2 + (i - firstRow) * rh;
                if (y > Height) break;
                FileRow row = rows[i];
                Rectangle rowRect = new Rectangle(1, y, Math.Max(1, contentRight - 1), rh);

                if (row.Selected)
                {
                    using (SolidBrush sb = new SolidBrush(Color.FromArgb(62, 2, 132, 199)))
                        e.Graphics.FillRectangle(sb, rowRect);
                }
                else if (i == hoverRow)
                {
                    using (SolidBrush hb = new SolidBrush(Color.FromArgb(26, 2, 132, 199)))
                        e.Graphics.FillRectangle(hb, rowRect);
                }

                if (i > firstRow)
                {
                    using (Pen sep = new Pen(Color.FromArgb(36, 148, 163, 184), 1f))
                        e.Graphics.DrawLine(sep, Pad, y, contentRight - 4, y);
                }

                for (int c = 0; c < widths.Length && c < row.SubItems.Length; c++)
                {
                    FileCell cell = row.SubItems[c];
                    Color color = cell.ForeColor.IsEmpty ? Color.FromArgb(15, 23, 42) : cell.ForeColor;
                    Rectangle cellRect = new Rectangle(xs[c] + 4, y, Math.Max(10, widths[c] - 8), rh);
                    TextRenderer.DrawText(e.Graphics, cell.Text, Font, cellRect, color,
                        TextFormatFlags.Left | TextFormatFlags.VerticalCenter | TextFormatFlags.EndEllipsis |
                        TextFormatFlags.NoPrefix);
                }
            }
            e.Graphics.Restore(state);
            DrawScrollbar(e.Graphics);
        }

        private void DrawScrollbar(Graphics g)
        {
            if (!NeedScroll) return;
            int trackX = Width - ScrollWidth + 4;
            int trackY = HeaderHeight + 4;
            int trackH = Math.Max(20, Height - HeaderHeight - 8);
            Rectangle track = new Rectangle(trackX, trackY, 5, trackH);
            using (GraphicsPath tp = UiGfx.RoundedRect(track, 3))
            using (SolidBrush tb = new SolidBrush(Color.FromArgb(38, 100, 116, 139)))
            {
                g.FillPath(tb, tp);
            }
            int visible = VisibleRows;
            int thumbH = Math.Max(30, trackH * visible / Math.Max(1, rows.Count));
            int maxFirst = Math.Max(1, rows.Count - visible);
            int travel = Math.Max(0, trackH - thumbH);
            int y = trackY + (int)Math.Round((double)travel * firstRow / maxFirst);
            Rectangle thumb = new Rectangle(trackX, y, 5, thumbH);
            using (GraphicsPath thp = UiGfx.RoundedRect(thumb, 3))
            using (SolidBrush thb = new SolidBrush(Color.FromArgb(130, 71, 85, 105)))
            {
                g.FillPath(thb, thp);
            }
        }

        private int RowAt(int y)
        {
            if (y < HeaderHeight) return -1;
            int idx = firstRow + (y - HeaderHeight - 2) / RowHeight;
            if (idx < 0 || idx >= rows.Count) return -1;
            return idx;
        }

        private void ClearSelection()
        {
            foreach (FileRow row in rows) row.Selected = false;
        }

        protected override void OnMouseDown(MouseEventArgs e)
        {
            base.OnMouseDown(e);
            if (e.Button != MouseButtons.Left) return;
            Focus();
            if (NeedScroll && e.X >= Width - ScrollWidth && e.Y >= HeaderHeight)
            {
                scrollDragging = true;
                scrollDragY = e.Y;
                scrollDragFirst = firstRow;
                Capture = true;
                return;
            }
            int idx = RowAt(e.Y);
            bool ctrl = (ModifierKeys & Keys.Control) == Keys.Control;
            bool shift = (ModifierKeys & Keys.Shift) == Keys.Shift;
            if (idx < 0)
            {
                if (!ctrl) ClearSelection();
                anchorRow = -1;
                Invalidate();
                return;
            }
            if (shift && anchorRow >= 0)
            {
                ClearSelection();
                int a = Math.Min(anchorRow, idx);
                int b = Math.Max(anchorRow, idx);
                for (int i = a; i <= b; i++) rows[i].Selected = true;
            }
            else
            {
                if (!ctrl) ClearSelection();
                rows[idx].Selected = ctrl ? !rows[idx].Selected : true;
                anchorRow = idx;
            }
            Invalidate();
        }

        protected override void OnMouseMove(MouseEventArgs e)
        {
            base.OnMouseMove(e);
            if (scrollDragging)
            {
                int visible = VisibleRows;
                int trackH = Math.Max(20, Height - HeaderHeight - 8);
                int thumbH = Math.Max(30, trackH * visible / Math.Max(1, rows.Count));
                int travel = Math.Max(1, trackH - thumbH);
                int maxFirst = Math.Max(1, rows.Count - visible);
                int dy = e.Y - scrollDragY;
                SetFirstRow(scrollDragFirst + (int)Math.Round((double)dy / travel * maxFirst));
                return;
            }
            int idx = RowAt(e.Y);
            if (idx != hoverRow)
            {
                hoverRow = idx;
                Invalidate();
            }
        }

        protected override void OnMouseUp(MouseEventArgs e)
        {
            base.OnMouseUp(e);
            if (scrollDragging)
            {
                scrollDragging = false;
                Capture = false;
                Invalidate();
            }
        }

        protected override void OnMouseLeave(EventArgs e)
        {
            base.OnMouseLeave(e);
            if (hoverRow != -1)
            {
                hoverRow = -1;
                Invalidate();
            }
        }

        protected override void OnMouseWheel(MouseEventArgs e)
        {
            base.OnMouseWheel(e);
            if (rows.Count <= VisibleRows) return;
            int lines = SystemInformation.MouseWheelScrollLines;
            if (lines <= 0) lines = 3;
            SetFirstRow(firstRow - Math.Sign(e.Delta) * lines);
        }

        protected override bool IsInputKey(Keys keyData)
        {
            if (keyData == Keys.Up || keyData == Keys.Down ||
                keyData == Keys.PageUp || keyData == Keys.PageDown)
                return true;
            return base.IsInputKey(keyData);
        }

        protected override void OnKeyDown(KeyEventArgs e)
        {
            base.OnKeyDown(e);
            if (e.KeyCode == Keys.Down) { SetFirstRow(firstRow + 1); e.Handled = true; }
            else if (e.KeyCode == Keys.Up) { SetFirstRow(firstRow - 1); e.Handled = true; }
            else if (e.KeyCode == Keys.PageDown) { SetFirstRow(firstRow + VisibleRows); e.Handled = true; }
            else if (e.KeyCode == Keys.PageUp) { SetFirstRow(firstRow - VisibleRows); e.Handled = true; }
            else if (e.Control && e.KeyCode == Keys.A)
            {
                foreach (FileRow row in rows) row.Selected = true;
                Invalidate();
                e.Handled = true;
            }
        }
    }

    internal class ListHost : GlassPanel
    {
        public Control Child;
        public int MaxChildHeight = 520;

        public void LayoutChild()
        {
            if (Child == null) return;
            int h = Math.Min(Height, MaxChildHeight);
            if (h < 1) h = Height;
            Child.SetBounds(0, 0, Width, h);
        }

        protected override void OnResize(EventArgs e)
        {
            base.OnResize(e);
            LayoutChild();
        }
    }

    internal static class UiGfx
    {
        public static GraphicsPath RoundedRect(Rectangle bounds, int radius)
        {
            GraphicsPath path = new GraphicsPath();
            int d = radius * 2;
            if (d > bounds.Width) d = bounds.Width;
            if (d > bounds.Height) d = bounds.Height;
            if (d <= 0)
            {
                path.AddRectangle(bounds);
                return path;
            }
            path.AddArc(bounds.X, bounds.Y, d, d, 180, 90);
            path.AddArc(bounds.Right - d, bounds.Y, d, d, 270, 90);
            path.AddArc(bounds.Right - d, bounds.Bottom - d, d, d, 0, 90);
            path.AddArc(bounds.X, bounds.Bottom - d, d, d, 90, 90);
            path.CloseFigure();
            return path;
        }
    }

    internal class GlassPanel : Panel
    {
        public GlassPanel()
        {
            SetStyle(ControlStyles.SupportsTransparentBackColor | ControlStyles.OptimizedDoubleBuffer |
                     ControlStyles.AllPaintingInWmPaint | ControlStyles.ResizeRedraw, true);
            DoubleBuffered = true;
            BackColor = Color.Transparent;
        }
    }

    internal class GlassTable : TableLayoutPanel
    {
        public GlassTable()
        {
            SetStyle(ControlStyles.SupportsTransparentBackColor | ControlStyles.OptimizedDoubleBuffer |
                     ControlStyles.AllPaintingInWmPaint | ControlStyles.ResizeRedraw, true);
            DoubleBuffered = true;
            BackColor = Color.Transparent;
        }
    }

    internal class GlassBar : Control
    {
        private int _value;
        private int _maximum = 100;

        public int Value
        {
            get { return _value; }
            set
            {
                int v = value;
                if (v < 0) v = 0;
                if (v > _maximum) v = _maximum;
                if (_value != v) { _value = v; Invalidate(); }
            }
        }

        public int Maximum
        {
            get { return _maximum; }
            set
            {
                _maximum = value < 1 ? 1 : value;
                if (_value > _maximum) _value = _maximum;
                Invalidate();
            }
        }

        public int Minimum
        {
            get { return 0; }
            set { }
        }

        public GlassBar()
        {
            SetStyle(ControlStyles.SupportsTransparentBackColor | ControlStyles.OptimizedDoubleBuffer |
                     ControlStyles.AllPaintingInWmPaint | ControlStyles.UserPaint | ControlStyles.ResizeRedraw, true);
            BackColor = Color.Transparent;
            Height = 18;
            TabStop = false;
        }

        protected override void OnPaint(PaintEventArgs e)
        {
            e.Graphics.SmoothingMode = SmoothingMode.AntiAlias;
            Rectangle track = new Rectangle(0, 0, Width - 1, Height - 1);
            if (track.Width <= 0 || track.Height <= 0) return;
            using (GraphicsPath path = UiGfx.RoundedRect(track, Height / 2))
            using (SolidBrush b = new SolidBrush(Color.FromArgb(60, 100, 116, 139)))
            {
                e.Graphics.FillPath(b, path);
            }
            int w = (int)Math.Round((double)(Width - 2) * _value / _maximum);
            if (w > 2)
            {
                Rectangle fill = new Rectangle(1, 1, w, Height - 2);
                using (GraphicsPath fp = UiGfx.RoundedRect(fill, Math.Min((Height - 2) / 2, w / 2)))
                using (LinearGradientBrush gb = new LinearGradientBrush(fill, Color.FromArgb(2, 132, 199),
                    Color.FromArgb(14, 165, 233), LinearGradientMode.Horizontal))
                {
                    e.Graphics.FillPath(gb, fp);
                }
            }
        }
    }

    internal class DropZone : Panel
    {
        private bool highlight;
        public bool Highlight
        {
            get { return highlight; }
            set { if (highlight != value) { highlight = value; Invalidate(); } }
        }

        public DropZone()
        {
            SetStyle(ControlStyles.SupportsTransparentBackColor | ControlStyles.OptimizedDoubleBuffer |
                     ControlStyles.AllPaintingInWmPaint | ControlStyles.ResizeRedraw, true);
            DoubleBuffered = true;
            BackColor = Color.Transparent;
            Cursor = Cursors.Hand;
        }

        protected override void OnPaint(PaintEventArgs e)
        {
            base.OnPaint(e);
            e.Graphics.SmoothingMode = SmoothingMode.AntiAlias;
            Rectangle r = new Rectangle(1, 1, Width - 3, Height - 3);
            if (r.Width <= 0 || r.Height <= 0) return;
            using (GraphicsPath path = UiGfx.RoundedRect(r, 12))
            {
                Color top = Highlight ? Color.FromArgb(238, 224, 242, 254) : Color.FromArgb(196, 255, 255, 255);
                Color bottom = Highlight ? Color.FromArgb(198, 186, 230, 253) : Color.FromArgb(152, 255, 255, 255);
                using (LinearGradientBrush b = new LinearGradientBrush(r, top, bottom, LinearGradientMode.Vertical))
                {
                    e.Graphics.FillPath(b, path);
                }
                Color line = Highlight ? Color.FromArgb(230, 2, 132, 199) : Color.FromArgb(145, 100, 116, 139);
                using (Pen pen = new Pen(line, 1.5f))
                {
                    pen.DashStyle = DashStyle.Dash;
                    pen.DashPattern = new float[] { 5f, 4f };
                    e.Graphics.DrawPath(pen, path);
                }
            }
        }
    }

    internal class CardPanel : Panel
    {
        public CardPanel()
        {
            SetStyle(ControlStyles.SupportsTransparentBackColor | ControlStyles.OptimizedDoubleBuffer |
                     ControlStyles.AllPaintingInWmPaint | ControlStyles.ResizeRedraw, true);
            DoubleBuffered = true;
            BackColor = Color.Transparent;
        }

        protected override void OnPaint(PaintEventArgs e)
        {
            e.Graphics.SmoothingMode = SmoothingMode.AntiAlias;
            Rectangle shadow = new Rectangle(1, 2, Width - 3, Height - 3);
            if (shadow.Width > 0 && shadow.Height > 0)
            {
                using (GraphicsPath sp = UiGfx.RoundedRect(shadow, 12))
                using (SolidBrush sb = new SolidBrush(Color.FromArgb(22, 15, 23, 42)))
                {
                    e.Graphics.FillPath(sb, sp);
                }
            }
            Rectangle r = new Rectangle(0, 0, Width - 2, Height - 3);
            if (r.Width <= 0 || r.Height <= 0) return;
            using (GraphicsPath path = UiGfx.RoundedRect(r, 12))
            {
                using (LinearGradientBrush b = new LinearGradientBrush(
                    new Rectangle(0, 0, Math.Max(1, Width), Math.Max(1, Height)),
                    Color.FromArgb(188, 255, 255, 255), Color.FromArgb(166, 248, 252, 255),
                    LinearGradientMode.Vertical))
                {
                    e.Graphics.FillPath(b, path);
                }
                using (Pen pen = new Pen(Color.FromArgb(160, 255, 255, 255), 1f))
                {
                    e.Graphics.DrawPath(pen, path);
                }
                using (Pen edge = new Pen(Color.FromArgb(105, 148, 163, 184), 1f))
                {
                    e.Graphics.DrawPath(edge, path);
                }
            }
        }
    }
}
