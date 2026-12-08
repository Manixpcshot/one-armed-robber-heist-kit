using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Drawing;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Reflection;
using System.Runtime.InteropServices;
using System.Security.Cryptography;
using System.Text;
using System.Windows.Forms;

internal sealed partial class HeistKit : Form
{
    private readonly Timer timer = new Timer { Interval = 16 };
    private readonly Stopwatch clock = Stopwatch.StartNew();
    private readonly string bridge, motionPath;
    private readonly bool preview;
    private readonly Image cover, icons;
    private readonly NotifyIcon tray;
    private readonly List<UiButton> buttons = new List<UiButton>();
    private Snapshot snapshot = new Snapshot();
    private string note = "", selected = "", pending = "", lastRequest = "";
    private int tab, bagPage;
    private float indicator;
    private bool reduced, pinned, closing;
    private double entryAt, pageAt, noteAt, nextSnapshot, nextHeartbeat, nextRequest, lastSnapshot, lastDismissed = -2;
    private IntPtr gameWindow;
    private Point cursor = new Point(-1, -1);

    [STAThread]
    private static void Main(string[] args)
    {
        Application.EnableVisualStyles();
        Application.SetCompatibleTextRenderingDefault(false);
        string directory = AppDomain.CurrentDomain.BaseDirectory;
        string config = ReadText(Path.Combine(directory, "bridge.txt"));
        string path = config.Length > 0 ? config : Path.Combine(directory, "bridge");
        bool preview = args.Contains("--preview");
        bool show = args.Contains("--show");
        bool first;
        string instance;
        using (var hash = SHA256.Create())
            instance = BitConverter.ToString(hash.ComputeHash(Encoding.UTF8.GetBytes(path.ToUpperInvariant())), 0, 8).Replace("-", "");
        using (var mutex = new System.Threading.Mutex(true, "Local\\OneArmedRobber.HeistKit." + instance, out first))
        {
            if (first || preview)
                Application.Run(new HeistKit(path, preview, show, args.Contains("--from-game"), args.Contains("--capture")));
            else if (show)
                TryWrite(Path.Combine(path, "desktop-request.txt"), DateTime.UtcNow.Ticks.ToString(CultureInfo.InvariantCulture));
        }
    }

    private HeistKit(string path, bool preview, bool show, bool fromGame, bool capture)
    {
        bridge = path;
        this.preview = preview;
        motionPath = Path.Combine(AppDomain.CurrentDomain.BaseDirectory, "motion.txt");
        reduced = ReadText(motionPath) == "1";
        cover = LoadImage("HeistKit.Cover");
        icons = LoadImage("HeistKit.Icons");
        LoadProfiles();
        InitEconomyInputs();
        InitIconTiles();
        Text = "Heist Kit";
        ClientSize = new Size(DesignWidth, DesignHeight);
        StartPosition = FormStartPosition.CenterScreen;
        AutoScaleMode = AutoScaleMode.None;
        FormBorderStyle = FormBorderStyle.None;
        DoubleBuffered = true;
        KeyPreview = true;
        TopMost = !preview;
        ShowInTaskbar = true;
        BackColor = Shell;
        lastRequest = ReadText(Path.Combine(bridge,"panel-request.txt"));
        lastDesktopRequest = ReadText(Path.Combine(bridge,"desktop-request.txt"));

        if (preview)
        {
            snapshot = Snapshot.Demo();
            if (capture && profiles.Count == 0)
            {
                var sample = new Profile { Name = "Roof run", Walk = 2, Jump = 1.5, Options = 8 };
                profiles.Add(sample);
                activeProfile = sample;
            }
            if (capture) Shown += (s,e) => BeginInvoke((Action)SavePreviews);
        }
        else
        {
            var menu = new ContextMenuStrip();
            menu.Items.Add("Open Heist Kit", null, (s,e) => OpenPanel(true));
            menu.Items.Add("Exit Heist Kit", null, (s,e) => Close());
            tray = new NotifyIcon {
                Text = "Heist Kit · F5 in game", Icon = SystemIcons.Application, ContextMenuStrip = menu, Visible = true
            };
            tray.DoubleClick += (s,e) => OpenPanel(true);
            Shown += (s,e) =>
            {
                if (show) OpenPanel(!fromGame);
                else Hide();
            };
        }
        timer.Tick += (s,e) => Tick();
        timer.Start();
    }

    private string lastDesktopRequest;
    private double Now { get { return clock.Elapsed.TotalSeconds; } }

    private void SavePreviews()
    {
        for (int i = 0; i < 8; i++)
        {
            tab = i == 7 ? 5 : i >= 5 ? 3 : i;
            sandboxPage = i == 5 || i == 6 ? i - 4 : 0;
            indicator = tab;
            entryAt = pageAt = -10;
            if (i == 1) selected = "1";
            if (i == 7) snapshot.Mode = "menu_private";
            profileInput.Visible = i == 4;
            ShowEconomyInputs(i == 7);
            using (var bitmap = new Bitmap(Width, Height))
            {
                DrawToBitmap(bitmap, ClientRectangle);
                bitmap.Save("HeistKit-preview-" + i + ".png");
            }
        }
        Close();
    }

    private static Image LoadImage(string name)
    {
        using (Stream stream = Assembly.GetExecutingAssembly().GetManifestResourceStream(name))
        {
            if (stream == null) return null;
            using (Image image = Image.FromStream(stream)) return new Bitmap(image);
        }
    }

    private void Tick()
    {
        double now = Now;
        if (!preview && now >= nextRequest)
        {
            nextRequest = now + .09;
            ProcessRequests(now);
        }
        if (!preview && now >= nextSnapshot)
        {
            nextSnapshot = now + .25;
            ReadSnapshot();
            if (Visible) Invalidate();
        }
        if (!Visible) return;
        if (!preview && !pinned && now - entryAt > .65 && now >= nextFocus)
        {
            nextFocus = now + .18;
            IntPtr foreground = GetForegroundWindow();
            bool aboveGame = foreground == Handle || IsGameWindow(foreground);
            if (TopMost != aboveGame) TopMost = aboveGame;
        }
        indicator = reduced ? tab : indicator + (tab - indicator) * .27f;
        if (Math.Abs(indicator - tab) < .01f) indicator = tab;
        if (!preview && !reduced && Opacity < 1)
            Opacity = Math.Min(1, .53 + Ease((now - entryAt) / .2) * .47);
        if (!reduced && (Math.Abs(indicator - tab) > .01f || now - pageAt < .24))
            Invalidate();
        else if (!reduced && tab == 1 && Visible && now >= nextRadar)
        {
            nextRadar = now + .03;
            Invalidate();
        }
    }

    private void ProcessRequests(double now)
    {
        if (now >= nextHeartbeat)
        {
            nextHeartbeat = now + .85;
            TryWrite(Path.Combine(bridge, "companion-heartbeat.txt"),
                DateTimeOffset.UtcNow.ToUnixTimeSeconds().ToString(CultureInfo.InvariantCulture));
        }
        string desktopPath = Path.Combine(bridge, "desktop-request.txt");
        string desktop = ReadText(desktopPath);
        if (desktop.Length > 0 && desktop != lastDesktopRequest)
        {
            lastDesktopRequest = desktop;
            if (Fresh(desktopPath, 5)) OpenPanel(true);
        }
        string path = Path.Combine(bridge, "panel-request.txt");
        string request = ReadText(path);
        if (request.Length == 0 || request == lastRequest) return;
        lastRequest = request;
        if (!Fresh(path, 5)) return;
        IntPtr foreground = GetForegroundWindow();
        if (IsGameWindow(foreground)) gameWindow = foreground;
        if (Visible) Dismiss();
        else if (now - lastDismissed > .45) OpenPanel(false);
    }

    private void ReadSnapshot()
    {
        Snapshot latest = Snapshot.Read(Path.Combine(bridge, "status.tsv"));
        if (latest.Live) lastSnapshot = Now;
        else if (snapshot.Live && Now - lastSnapshot < 4) return;

        if (latest.Session != snapshot.Session)
        {
            selected = "";
            bagPage = 0;
            pending = "";
            note = "";
        }
        snapshot = latest;
        if (pending.Length == 0) return;
        if (snapshot.EconomyAck == pending)
        {
            pending = "";
            Feedback(snapshot.EconomyResult == "ok" ? "Game confirmed the economy change." : "This value is unavailable in the current mission.");
        }
        else if (snapshot.Acknowledged == pending)
        {
            pending = "";
            Feedback("Applied to the current player.");
        }
        else if (Now - noteAt > 3)
        {
            pending = "";
            Feedback("Game did not confirm the change. Try again after loading.");
        }
    }

    private void OpenPanel(bool stayOpen)
    {
        if (closing || IsDisposed) return;
        IntPtr foreground = GetForegroundWindow();
        if (IsGameWindow(foreground)) gameWindow = foreground;
        pinned = stayOpen;
        var screen = gameWindow == IntPtr.Zero ? Screen.FromPoint(Cursor.Position) : Screen.FromHandle(gameWindow);
        Rectangle work = screen.WorkingArea;
        double scale = Math.Min(1, Math.Min((work.Width - 24d) / DesignWidth, (work.Height - 24d) / DesignHeight));
        Size = new Size((int)(DesignWidth * scale), (int)(DesignHeight * scale));
        Location = new Point(work.X + (work.Width - Width) / 2, work.Y + (work.Height - Height) / 2);
        entryAt = pageAt = Now;
        Opacity = reduced ? 1 : .53;
        TopMost = !preview;
        Show();
        ShowWindow(Handle, 5);
        Activate();
        ReadSnapshot();
    }

    private void Dismiss()
    {
        if (preview) { Close(); return; }
        Hide();
        lastDismissed = Now;
        pinned = false;
        if (gameWindow != IntPtr.Zero) SetForegroundWindow(gameWindow);
    }

    private void ChangeTab(int next)
    {
        if (tab == next) return;
        tab = next;
        if (profileInput != null) profileInput.Visible = next == 4;
        ShowEconomyInputs(next == 5);
        pageAt = Now;
        cursor = new Point(-1, -1);
        Invalidate();
    }

    private void ToggleMotion()
    {
        reduced = !reduced;
        if (reduced) Opacity = 1;
        TryWrite(motionPath, reduced ? "1" : "0");
    }

    protected override bool ProcessCmdKey(ref Message msg, Keys keyData)
    {
        if (keyData == Keys.F5 || keyData == Keys.Escape) { Dismiss(); return true; }
        if (!(ActiveControl is TextBox) && keyData >= Keys.D1 && keyData <= Keys.D6)
        { ChangeTab(keyData - Keys.D1); return true; }
        return base.ProcessCmdKey(ref msg, keyData);
    }

    private double nextFocus, nextRadar;

    private void Practice(double walk, double jump, bool protect)
    {
        Practice(walk, jump, protect, snapshot.Options);
    }

    private void Practice(double walk, double jump, bool protect, int options)
    {
        if (!snapshot.PracticeReady || pending.Length > 0) return;
        if (preview)
        {
            snapshot.Walk = walk; snapshot.Jump = jump; snapshot.Protected = protect;
            snapshot.Options = options;
            Feedback("Preview setting changed.");
            return;
        }
        string nonce = DateTime.UtcNow.Ticks.ToString(CultureInfo.InvariantCulture);
        string line = string.Join("\t", new[] {
            snapshot.Session, nonce, walk.ToString(CultureInfo.InvariantCulture),
            jump.ToString(CultureInfo.InvariantCulture), protect ? "1" : "0", options.ToString(CultureInfo.InvariantCulture)
        });
        if (TryWrite(Path.Combine(bridge, "practice.tsv"), line))
        {
            pending = nonce;
            Feedback("Waiting for the game to apply changes…");
        }
        else Feedback("Could not write to the game bridge. Run the installer again.");
    }

    private void Feedback(string text)
    {
        note = text;
        noteAt = Now;
    }

    private static bool IsGameWindow(IntPtr handle)
    {
        if (handle == IntPtr.Zero) return false;
        uint process;
        GetWindowThreadProcessId(handle, out process);
        try
        {
            using (Process p = Process.GetProcessById((int)process))
                return p.ProcessName == "OAR-Win64-Shipping" || p.ProcessName == "OAR";
        }
        catch (ArgumentException) { return false; }
        catch (InvalidOperationException) { return false; }
    }

    private static string ReadText(string path)
    {
        try
        {
            using (var stream = new FileStream(path, FileMode.Open, FileAccess.Read, FileShare.ReadWrite | FileShare.Delete))
            using (var reader = new StreamReader(stream)) return reader.ReadToEnd().Trim();
        }
        catch (IOException) { return ""; }
        catch (UnauthorizedAccessException) { return ""; }
    }

    private static bool TryWrite(string path, string value)
    {
        string temporary = path + "." + Guid.NewGuid().ToString("N") + ".tmp";
        try
        {
            File.WriteAllText(temporary, value);
            if (File.Exists(path)) File.Replace(temporary, path, null);
            else File.Move(temporary, path);
            return true;
        }
        catch (IOException) { return false; }
        catch (UnauthorizedAccessException) { return false; }
        finally
        {
            try { File.Delete(temporary); }
            catch (IOException) {}
            catch (UnauthorizedAccessException) {}
        }
    }

    private static bool Fresh(string path, int seconds)
    {
        return DateTime.UtcNow - File.GetLastWriteTimeUtc(path) < TimeSpan.FromSeconds(seconds);
    }

    protected override void OnFormClosing(FormClosingEventArgs e)
    {
        closing = true;
        base.OnFormClosing(e);
    }

    protected override void Dispose(bool disposing)
    {
        if (disposing)
        {
            timer.Dispose();
            if (tray != null) { tray.ContextMenuStrip.Dispose(); tray.Dispose(); }
            if (cover != null) cover.Dispose();
            if (icons != null) icons.Dispose();
            foreach (var tile in iconTiles) if (tile != null) tile.Dispose();
            DisposeFonts();
        }
        base.Dispose(disposing);
    }

    [DllImport("user32.dll")] private static extern IntPtr GetForegroundWindow();
    [DllImport("user32.dll")] private static extern bool SetForegroundWindow(IntPtr window);
    [DllImport("user32.dll")] private static extern bool ShowWindow(IntPtr window, int command);
    [DllImport("user32.dll")] private static extern uint GetWindowThreadProcessId(IntPtr window, out uint process);
}
