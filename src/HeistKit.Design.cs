using System;
using System.Drawing;
using System.Drawing.Drawing2D;
using System.Drawing.Imaging;
using System.Linq;
using System.Windows.Forms;

internal sealed partial class HeistKit
{
    private const int DesignWidth = 1000, DesignHeight = 620;
    private static readonly Color Shell = Color.FromArgb(13, 12, 24), Side = Color.FromArgb(23, 21, 39),
        Card = Color.FromArgb(29, 27, 47), Raised = Color.FromArgb(44, 37, 66),
        Edge = Color.FromArgb(61, 49, 85), Paper = Color.FromArgb(250, 244, 251),
        Muted = Color.FromArgb(188, 176, 203), Mint = Color.FromArgb(153, 241, 220),
        Gold = Color.FromArgb(255, 184, 96), Ink = Color.FromArgb(16, 38, 35);
    private readonly Font display = new Font("Segoe UI", 26, FontStyle.Bold),
        brand = new Font("Segoe UI", 17, FontStyle.Bold), heading = new Font("Segoe UI", 14, FontStyle.Bold),
        body = new Font("Segoe UI", 11), buttonFont = new Font("Segoe UI", 10, FontStyle.Bold),
        small = new Font("Segoe UI", 9), label = new Font("Segoe UI", 8, FontStyle.Bold),
        numbers = new Font("Bahnschrift", 26, FontStyle.Bold);

    private sealed class UiButton
    {
        public Rectangle Bounds;
        public Action Click;
    }
    private float scaleX = 1, scaleY = 1;
    private int contentOffset;

    protected override void OnPaint(PaintEventArgs e)
    {
        base.OnPaint(e);
        Graphics g = e.Graphics;
        g.SmoothingMode = SmoothingMode.AntiAlias;
        g.TextRenderingHint = System.Drawing.Text.TextRenderingHint.AntiAliasGridFit;
        g.InterpolationMode = InterpolationMode.HighQualityBicubic;
        scaleX = ClientSize.Width / (float)DesignWidth;
        scaleY = ClientSize.Height / (float)DesignHeight;
        g.ScaleTransform(scaleX, scaleY);
        buttons.Clear();
        g.Clear(Shell);
        Gradient(g, new Rectangle(2, 2, 996, 616), 18, Edge, Color.FromArgb(11, 20, 30));
        Panel(g, new Rectangle(3, 3, 994, 614), 17, Shell);
        Rule(g, 222, 4, 540, 4, Gold);
        Rule(g, 540, 4, 970, 4, Edge);
        Sidebar(g);

        double motion = reduced ? 1 : Ease((Now - pageAt) / .23);
        contentOffset = (int)Math.Round((1 - motion) * 13);
        var state = g.Save();
        g.TranslateTransform(contentOffset, 0);
        if (tab == 0) Overview(g);
        else if (tab == 1) Tracker(g);
        else if (tab == 2) PracticeView(g);
        else if (tab == 3) ModsView(g);
        else if (tab == 4) ProfilesView(g);
        else EconomyView(g);
        if (motion < 1)
        {
            using (var wash = new SolidBrush(Color.FromArgb((int)(76 * (1 - motion)), Shell)))
                g.FillRectangle(wash, 224, 18, 753, 536);
        }
        g.Restore(state);
        contentOffset = 0;
        Footer(g);
    }

    private void Sidebar(Graphics g)
    {
        Panel(g, new Rectangle(10, 10, 198, 600), 15, Side);
        Gradient(g, new Rectangle(23, 24, 57, 57), 12, Raised, Shell);
        DrawIcon(g, 0, new Rectangle(24, 24, 55, 55));
        TextAt(g, "HEIST KIT", brand, Paper, 86, 28);
        TextAt(g, "ONE-ARMED ROBBER", label, Muted, 87, 60);
        Rule(g, 25, 99, 193, 99, Edge);

        TextAt(g, "MISSION", label, Muted, 29, 116);
        var names = new[] { "Overview", "Bag tracker", "Practice", "Sandbox", "Profiles", "Economy" };
        var art = new[] { 1, 2, 3, 0, 3, 1 };
        int marker = 146 + (int)(indicator * 55);
        Panel(g, new Rectangle(18, marker + 2, 3, 39), 1, Mint);
        for (int i = 0; i < names.Length; i++)
        {
            int destination = i;
            int y = 144 + i * 55;
            var bounds = new Rectangle(25, y, 168, 45);
            Button(g, bounds, "", () => ChangeTab(destination), i == tab);
            DrawIcon(g, art[i], new Rectangle(31, y + 6, 32, 32));
            TextAt(g, names[i], buttonFont, i == tab ? Ink : Paper, 70, y + 13);
        }

        Rule(g, 25, 482, 193, 482, Edge);
        Button(g, new Rectangle(25, 495, 168, 32), reduced ? "Motion reduced" : "Reduce motion", ToggleMotion);
        TextAt(g, "v1.5.1", small, Muted, 29, 535);
        Button(g, new Rectangle(25, 559, 168, 36), "Back to game", Dismiss);
    }

    private void Overview(Graphics g)
    {
        var hero = new Rectangle(226, 21, 751, 245);
        Panel(g, hero, 16, Card);
        if (cover != null)
        {
            var state = g.Save();
            using (var clip = Shape(hero, 16)) g.SetClip(clip);
            int crop = Math.Min(cover.Height, (int)(cover.Width * hero.Height / (double)hero.Width));
            g.DrawImage(cover, hero, new Rectangle(0, (cover.Height - crop) / 2, cover.Width, crop), GraphicsUnit.Pixel);
            using (var shade = new LinearGradientBrush(hero, Color.FromArgb(254, Shell), Color.FromArgb(0, Shell), 8f))
                g.FillRectangle(shade, hero);
            g.Restore(state);
        }
        Frame(g, hero, 16, Edge);
        DrawAccents(g, 921, 41);
        Status(g, 246, 40);
        TextAt(g, "Mission overview", display, Paper, 246, 80);
        TextAt(g, Detail(), body, Muted, 248, 140);
        Button(g, new Rectangle(248, 190, 185, 39), "Open bag tracker", () => ChangeTab(1), true);
        Button(g, new Rectangle(446, 190, 159, 39), "Open Economy", () => ChangeTab(5), snapshot.EconomyReady);

        int y = 283;
        Metric(g, new Rectangle(226, y, 241, 121), 1, "TRACKED BAGS", snapshot.PracticeReady ? snapshot.Bags.Count.ToString() : "—");
        Metric(g, new Rectangle(481, y, 241, 121), 0, "VALUE IN BAGS", snapshot.PracticeReady ? snapshot.Value.ToString("N0") : "—");
        Metric(g, new Rectangle(736, y, 241, 121), 2, "MISSION TIME",
            snapshot.PracticeReady ? TimeSpan.FromSeconds(snapshot.Seconds).ToString(@"mm\:ss") : "—");
        Box(g, new Rectangle(226, 423, 751, 128));
        TextAt(g, "Practice controls", heading, Paper, 246, 444);
        TextAt(g, snapshot.PracticeReady ? "Movement, jump and health controls are ready." : SessionHint(), body, Muted, 247, 480);
        Button(g, new Rectangle(796, 471, 157, 38), "Open practice", () => ChangeTab(2));
    }

    private bool filledBags, sortByValue;

    private void Tracker(Graphics g)
    {
        var bags = snapshot.Bags.Where(bag => !filledBags || bag.Items > 0);
        var visible = (sortByValue ? bags.OrderByDescending(bag => bag.Value).ThenBy(bag => bag.Distance) : bags).ToArray();
        PageTitle(g, "Bag tracker", "Locate bags by distance and select one to highlight it on the radar.", 2);
        var radar = new Rectangle(226, 126, 363, 425);
        Box(g, radar);
        Box(g, new Rectangle(604, 126, 373, 425));
        TextAt(g, "Relative position", heading, Paper, 246, 146);
        TextAt(g, "Top view  ·  metres", small, Muted, 247, 178);
        int cx = 406, cy = 337, radius = 121;
        using (var pen = new Pen(Edge))
        {
            for (int ring = 1; ring <= 3; ring++)
                g.DrawEllipse(pen, cx - ring * 40, cy - ring * 40, ring * 80, ring * 80);
            g.DrawLine(pen, cx - radius, cy, cx + radius, cy);
            g.DrawLine(pen, cx, cy - radius, cx, cy + radius);
        }
        if (!reduced && snapshot.PracticeReady)
        {
            float angle = (float)(Now * 72 % 360);
            using (var brush = new SolidBrush(Color.FromArgb(31, Mint)))
                g.FillPie(brush, cx - radius, cy - radius, radius * 2, radius * 2, angle, 43);
        }
        Dot(g, cx, cy, 5, Mint);
        double extent = 5;
        foreach (Bag b in visible)
            extent = Math.Max(extent, Math.Max(Math.Abs(b.X), Math.Abs(b.Y)));
        extent = Math.Ceiling(extent / 5) * 5;
        double radarScale = 104 / extent;
        foreach (Bag b in visible)
        {
            bool active = b.Id == selected;
            int x = cx + (int)(b.X * radarScale), y = cy - (int)(b.Y * radarScale);
            if (active) Dot(g, x, y, 10, Color.FromArgb(62, Gold));
            Dot(g, x, y, active ? 6 : 4, Gold);
        }
        TextAt(g, "●  YOU", label, Mint, 247, 491);
        TextAt(g, "●  BAGS", label, Gold, 314, 491);
        TextAt(g, extent.ToString("0") + " m scale", small, Muted, 480, 490);

        TextAt(g, "Tracked bags", heading, Paper, 624, 145);
        TextAt(g, visible.Length + " found", small, Mint, 895, 150);
        Button(g, new Rectangle(622, 180, 160, 30), sortByValue ? "Sort: value" : "Sort: nearest", () => { sortByValue = !sortByValue; bagPage = 0; }, sortByValue);
        Button(g, new Rectangle(795, 180, 165, 30), filledBags ? "Filled only" : "All bags", () => { filledBags = !filledBags; bagPage = 0; }, filledBags);
        if (visible.Length == 0)
            TextAt(g, snapshot.PracticeReady ? "No bags match this filter." : SessionHint(), small, Muted, 625, 228);
        int pages = Math.Max(1, (visible.Length + 3) / 4);
        bagPage = Math.Min(bagPage, pages - 1);
        for (int i = 0; i < 4 && bagPage * 4 + i < visible.Length; i++)
        {
            Bag bag = visible[bagPage * 4 + i];
            int y = 219 + i * 55;
            bool active = bag.Id == selected;
            Button(g, new Rectangle(622, y, 338, 48), "", () => selected = bag.Id, active);
            DrawIcon(g, 1, new Rectangle(630, y + 7, 32, 32));
            TextAt(g, "Bag " + (snapshot.Bags.IndexOf(bag) + 1), buttonFont, active ? Ink : Paper, 669, y + 7);
            TextAt(g, bag.Items + " items  ·  " + bag.Value.ToString("N0") + " value", small, active ? Ink : Muted, 669, y + 27);
            TextAt(g, bag.Distance.ToString("0.0") + " m", buttonFont, active ? Ink : Gold, 896, y + 15);
        }
        Button(g, new Rectangle(622, 479, 71, 34), "Prev", () => bagPage--, false, bagPage > 0);
        TextAt(g, (bagPage + 1) + " / " + pages, small, Muted, 769, 488);
        Button(g, new Rectangle(889, 479, 71, 34), "Next", () => bagPage++, false, bagPage + 1 < pages);
    }

    private void PracticeView(Graphics g)
    {
        PageTitle(g, "Practice", snapshot.PracticeReady ? "Settings apply to the current player." : SessionHint(), 3);
        bool unlocked = snapshot.PracticeReady && pending.Length == 0;
        PracticeRow(g, 126, "Movement speed", snapshot.Walk, unlocked, factor => Practice(factor, snapshot.Jump, snapshot.Protected));
        PracticeRow(g, 223, "Jump strength", snapshot.Jump, unlocked, factor => Practice(snapshot.Walk, factor, snapshot.Protected));
        Box(g, new Rectangle(226, 320, 751, 117));
        TextAt(g, "Damage protection", heading, Paper, 246, 339);
        TextAt(g, "Damage flag and health refill while alive.", small, Muted, 247, 374);
        TextAt(g, snapshot.MaxHealth > 0 ? Math.Round(snapshot.Health) + " / " + Math.Round(snapshot.MaxHealth) + " HP" : "— HP",
            small, snapshot.Protected ? Mint : Muted, 247, 400);
        Button(g, new Rectangle(787, 363, 166, 38), snapshot.Protected ? "Disable guard" : "Enable guard",
            () => Practice(snapshot.Walk, snapshot.Jump, !snapshot.Protected), snapshot.Protected, unlocked);
        Box(g, new Rectangle(226, 452, 751, 99));
        TextAt(g, "Restore baseline", heading, Paper, 246, 472);
        TextAt(g, "Restore the current character's movement and damage settings.", small, Muted, 247, 508);
        Button(g, new Rectangle(787, 483, 166, 36), "Reset practice", () => Practice(1, 1, false, 0), false, unlocked);
    }

    private void PracticeRow(Graphics g, int y, string caption, double current, bool enabled, Action<double> change)
    {
        Box(g, new Rectangle(226, y, 751, 82));
        TextAt(g, caption, heading, Paper, 246, y + 15);
        TextAt(g, current.ToString("0.#") + "× active", small, Mint, 247, y + 50);
        double[] options = { 1, 1.5, 2, 3 };
        for (int i = 0; i < options.Length; i++)
        {
            double value = options[i];
            Button(g, new Rectangle(572 + i * 97, y + 22, 87, 37), value.ToString("0.#") + "×",
                () => change(value), current == value, enabled);
        }
    }

    private void PageTitle(Graphics g, string title, string hint, int icon)
    {
        Gradient(g, new Rectangle(227, 24, 58, 60), 12, Raised, Side);
        DrawIcon(g, icon, new Rectangle(228, 25, 56, 56));
        TextAt(g, title, display, Paper, 298, 26);
        TextAt(g, hint, small, Muted, 300, 79);
        Rule(g, 227, 107, 977, 107, Edge);
        Rule(g, 227, 107, 349, 107, Gold);
        DrawAccents(g, 921, 41);
    }

    private static void DrawAccents(Graphics g, int x, int y)
    {
        using (var edge = new Pen(Gold, 1.4f))
        using (var dim = new Pen(Edge, 1.4f))
        {
            for (int i = 0; i < 4; i++)
                g.DrawLine(i == 0 ? edge : dim, x + 10 * i, y + 16, x + 10 * i + 8, y);
        }
    }

    private void Metric(Graphics g, Rectangle bounds, int icon, string title, string value)
    {
        Box(g, bounds);
        DrawIcon(g, icon, new Rectangle(bounds.X + 162, bounds.Y + 15, 61, 61));
        TextAt(g, title, label, Muted, bounds.X + 17, bounds.Y + 20);
        TextAt(g, value, numbers, Gold, bounds.X + 15, bounds.Y + 54);
    }

    private void Footer(Graphics g)
    {
        Box(g, new Rectangle(226, 563, 751, 43));
        bool feedback = note.Length > 0 && Now - noteAt < 5;
        if (feedback)
        {
            Dot(g, 244, 585, 4, pending.Length > 0 ? Gold : Mint);
            TextAt(g, note, small, Paper, 255, 576);
        }
        else if (tab != 0) Status(g, 241, 575);
        TextAt(g, "F5 / ESC  ·  CLOSE", label, Muted, 854, 577);
    }

    private void Status(Graphics g, int x, int y)
    {
        Color color = snapshot.PracticeReady || snapshot.EconomyReady ? Mint : Gold;
        Dot(g, x + 5, y + 9, 3, color);
        TextAt(g, StatusLabel(), label, color, x + 15, y + 2);
    }

    private string StatusLabel()
    {
        if (preview) return "INTERFACE PREVIEW";
        if (!snapshot.Live) return "WAITING FOR GAME";
        if (snapshot.Mode == "private") return "PRIVATE SESSION  ·  1 PLAYER";
        if (snapshot.Mode == "solo") return "SOLO MISSION";
        if (snapshot.Mode == "menu_private") return snapshot.EconomyReady ? "PRIVATE MAIN MENU  ·  ECONOMY READY" : "PRIVATE MAIN MENU  ·  LOADING PROFILE";
        if (snapshot.Mode == "menu") return "CONNECTED  ·  MAIN MENU";
        if (snapshot.Mode == "loading") return "CONNECTED  ·  LOADING";
        return "PRACTICE LOCKED";
    }

    private string SessionHint()
    {
        if (!snapshot.Live) return "Start One-Armed Robber to connect.";
        if (snapshot.Mode == "menu_private") return snapshot.EconomyReady ? "Economy is ready. Start a mission for practice tools." : "Waiting for your game profile to load.";
        if (snapshot.Mode == "menu") return "Set Lobby type to Private and play alone.";
        if (snapshot.Mode == "loading") return "Waiting for the mission to load.";
        return "Practice requires a private lobby with one player.";
    }
    private string Detail() { return snapshot.PracticeReady ? snapshot.Map : SessionHint(); }
    private void Button(Graphics g, Rectangle bounds, string caption, Action action, bool active = false, bool enabled = true)
    {
        Rectangle input = bounds;
        input.Offset(contentOffset, 0);
        bool hovered = enabled && input.Contains(cursor);
        if (enabled) buttons.Add(new UiButton { Bounds = input, Click = action });
        Color top = active ? Mint : hovered ? Color.FromArgb(43, 69, 84) : Raised;
        Color bottom = active ? Color.FromArgb(93, 193, 163) : Card;
        if (!enabled) { top = Color.FromArgb(22, 34, 47); bottom = Side; }
        Rectangle face = bounds;
        if (hovered && !reduced) face.Offset(0, -2);
        Panel(g, new Rectangle(bounds.X, bounds.Y + 3, bounds.Width, bounds.Height), 9, Shell);
        Gradient(g, face, 9, top, bottom);
        Frame(g, face, 9, active && enabled ? Mint : Edge);
        if (caption.Length == 0) return;
        SizeF size = g.MeasureString(caption, buttonFont);
        Color ink = !enabled ? Color.FromArgb(112, 136, 151) : active ? Ink : Paper;
        TextAt(g, caption, buttonFont, ink, face.X + (int)((face.Width - size.Width) / 2),
            face.Y + (int)((face.Height - size.Height) / 2));
    }

    protected override void OnMouseMove(MouseEventArgs e)
    {
        base.OnMouseMove(e);
        cursor = new Point((int)(e.X / scaleX), (int)(e.Y / scaleY));
        Cursor = buttons.Exists(button => button.Bounds.Contains(cursor)) ? Cursors.Hand : Cursors.Default;
        Invalidate();
    }

    protected override void OnMouseLeave(EventArgs e)
    {
        base.OnMouseLeave(e);
        cursor = new Point(-1, -1);
        Invalidate();
    }

    protected override void OnMouseUp(MouseEventArgs e)
    {
        base.OnMouseUp(e);
        if (e.Button != MouseButtons.Left) return;
        Point point = new Point((int)(e.X / scaleX), (int)(e.Y / scaleY));
        UiButton button = buttons.Find(candidate => candidate.Bounds.Contains(point));
        if (button != null) button.Click();
        Invalidate();
    }

    private readonly Bitmap[] iconTiles = new Bitmap[4];

    private void InitIconTiles()
    {
        if (icons == null) return;
        int width = icons.Width / 2, height = icons.Height / 2;
        int insetX = width / 36, insetY = height / 36;
        using (var attributes = new ImageAttributes())
        {
            attributes.SetColorKey(Color.FromArgb(0, 0, 0), Color.FromArgb(23, 31, 40));
            for (int i = 0; i < iconTiles.Length; i++)
            {
                var tile = new Bitmap(96, 96, PixelFormat.Format32bppPArgb);
                using (var canvas = Graphics.FromImage(tile))
                {
                    canvas.InterpolationMode = InterpolationMode.HighQualityBicubic;
                    canvas.DrawImage(icons, new Rectangle(0, 0, tile.Width, tile.Height),
                        i % 2 * width + insetX, i / 2 * height + insetY, width - insetX * 2, height - insetY * 2,
                        GraphicsUnit.Pixel, attributes);
                }
                iconTiles[i] = tile;
            }
        }
    }

    private void DrawIcon(Graphics g, int index, Rectangle destination)
    {
        Bitmap tile = iconTiles[index];
        if (tile != null) g.DrawImage(tile, destination);
    }

    private static double Ease(double t)
    {
        t = Math.Max(0, Math.Min(1, t));
        return 1 - (1 - t) * (1 - t) * (1 - t);
    }
    private static GraphicsPath Shape(Rectangle r, int radius)
    {
        var path = new GraphicsPath();
        int d = radius * 2;
        path.AddArc(r.X, r.Y, d, d, 180, 90);
        path.AddArc(r.Right - d, r.Y, d, d, 270, 90);
        path.AddArc(r.Right - d, r.Bottom - d, d, d, 0, 90);
        path.AddArc(r.X, r.Bottom - d, d, d, 90, 90);
        path.CloseFigure();
        return path;
    }
    private static void Box(Graphics g, Rectangle r)
    {
        Gradient(g, r, 13, Card, Side);
        Frame(g, r, 13, Edge);
    }
    private static void Gradient(Graphics g, Rectangle r, int radius, Color top, Color bottom)
    {
        using (var path = Shape(r, radius))
        using (var brush = new LinearGradientBrush(r, top, bottom, LinearGradientMode.Vertical))
            g.FillPath(brush, path);
    }
    private static void Panel(Graphics g, Rectangle r, int radius, Color color)
    {
        using (var path = Shape(r, radius)) using (var brush = new SolidBrush(color)) g.FillPath(brush, path);
    }
    private static void Frame(Graphics g, Rectangle r, int radius, Color color)
    {
        using (var path = Shape(r, radius)) using (var pen = new Pen(color)) g.DrawPath(pen, path);
    }
    private static void Rule(Graphics g, int x1, int y1, int x2, int y2, Color color)
    {
        using (var pen = new Pen(color)) g.DrawLine(pen, x1, y1, x2, y2);
    }
    private static void Dot(Graphics g, int x, int y, int radius, Color color)
    {
        using (var brush = new SolidBrush(color)) g.FillEllipse(brush, x - radius, y - radius, 2 * radius, 2 * radius);
    }
    private static void TextAt(Graphics g, string value, Font font, Color color, int x, int y)
    {
        using (var brush = new SolidBrush(color)) g.DrawString(value, font, brush, x, y);
    }
    private void DisposeFonts()
    {
        display.Dispose(); brand.Dispose(); heading.Dispose(); body.Dispose();
        buttonFont.Dispose(); small.Dispose(); label.Dispose(); numbers.Dispose();
    }
}
