using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Drawing;
using System.Drawing.Drawing2D;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Reflection;
using System.Runtime.InteropServices;
using System.Windows.Forms;

internal sealed class HeistKit : Form
{
    private static readonly Color Ink=Color.FromArgb(11,17,28), Panel=Color.FromArgb(21,31,49),
        Border=Color.FromArgb(42,59,82), Paper=Color.FromArgb(242,246,253), Muted=Color.FromArgb(155,177,204),
        Mint=Color.FromArgb(110,229,212), Gold=Color.FromArgb(255,176,83);
    private readonly Timer timer = new Timer { Interval=65 };
    private readonly Font display=new Font("Segoe UI", 26, FontStyle.Bold), heading=new Font("Segoe UI", 15, FontStyle.Bold),
        body=new Font("Segoe UI", 11), small=new Font("Segoe UI", 9);
    private readonly List<KeyValuePair<Rectangle,Action>> buttons = new List<KeyValuePair<Rectangle,Action>>();
    private readonly Image cover;
    private NotifyIcon tray;
    private readonly bool preview;
    private readonly string bridge;
    private string note="", tab="Overview", selected="";
    private bool keyHeld;
    private IntPtr gameWindow;
    private int frame;
    private Snapshot snapshot=new Snapshot();
    private double walk=1, jump=1;
    private bool protection;
    private string session="";
    private int bagPage;
    private DateTime focusUntil;
    private DateTime lastSnapshot;
    private long commandNumber;

    [STAThread]
    private static void Main(string[] args)
    {
        Application.EnableVisualStyles();
        Application.SetCompatibleTextRenderingDefault(false);
        string directory=AppDomain.CurrentDomain.BaseDirectory;
        string config=Path.Combine(directory,"bridge.txt");
        string path=File.Exists(config) ? File.ReadAllText(config).Trim() : Path.Combine(directory,"bridge");
        bool preview=args.Contains("--preview");
        bool first;
        using(var mutex=new System.Threading.Mutex(true,"Local\\OneArmedRobber.HeistKit",out first))
            if(first||preview) Application.Run(new HeistKit(path,preview,args.Contains("--capture")));
    }

    private HeistKit(string path, bool preview, bool capture)
    {
        bridge=path;
        this.preview=preview;
        Text="Heist Kit";
        ClientSize=new Size(956,590);
        StartPosition=FormStartPosition.CenterScreen;
        FormBorderStyle=FormBorderStyle.None;
        DoubleBuffered=true;
        KeyPreview=true;
        TopMost=!preview;
        ShowInTaskbar=preview;
        BackColor=Ink;
        Stream art=Assembly.GetExecutingAssembly().GetManifestResourceStream("HeistKit.Cover");
        if (art!=null)
        {
            using (art)
            using (Image image=Image.FromStream(art))
                cover=new Bitmap(image);
        }
        KeyDown+=(s,e)=> { if (e.KeyCode==Keys.Escape) Dismiss(); };
        timer.Tick+=(s,e)=>Tick();
        timer.Start();
        if (preview)
        {
            snapshot=Snapshot.Demo();
            if (capture) Shown+=(s,e)=>BeginInvoke((Action)delegate
            {
                using (var bitmap=new Bitmap(Width,Height)) { DrawToBitmap(bitmap,ClientRectangle); bitmap.Save("HeistKit-preview.png"); }
                Close();
            });
        }
        else
        {
            var menu=new ContextMenuStrip();
            menu.Items.Add("Exit Heist Kit",null,(s,e)=>Close());
            tray=new NotifyIcon { Text="Heist Kit · F5 in game",Icon=SystemIcons.Application,ContextMenuStrip=menu,Visible=true };
            Shown+=(s,e)=>Hide();
        }
    }

    private void Tick()
    {
        if (preview) return;
        IntPtr foreground=GetForegroundWindow();
        bool gameActive=IsGameWindow(foreground);
        if (gameActive) gameWindow=foreground;
        bool pressed=(GetAsyncKeyState(0x74)&0x8000)!=0;
        if (pressed&&!keyHeld&&(gameActive||(Visible&&foreground==Handle)))
        {
            if (Visible) Dismiss();
            else
            {
                var screen=Screen.FromHandle(gameWindow).WorkingArea;
                Location=new Point(screen.X+(screen.Width-Width)/2,screen.Y+(screen.Height-Height)/2);
                focusUntil=DateTime.UtcNow.AddMilliseconds(450);
                Opacity=.65;
                Show(); Activate();
            }
        }
        keyHeld=pressed;
        if (!Visible) return;
        if (Opacity<1) Opacity=Math.Min(1,Opacity+.18);
        if (!gameActive&&foreground!=Handle&&DateTime.UtcNow>focusUntil)
        {
            Hide();
            return;
        }
        if (++frame%5!=0) return;
        Snapshot latest=Snapshot.Read(Path.Combine(bridge,"status.tsv"));
        if(latest.Live) lastSnapshot=DateTime.UtcNow;
        else if(DateTime.UtcNow-lastSnapshot<TimeSpan.FromSeconds(4)) return;
        snapshot=latest;
        if (snapshot.Session!=session)
        {
            session=snapshot.Session;
            walk=snapshot.Walk; jump=snapshot.Jump; protection=snapshot.Protected;
            selected=""; bagPage=0; note="";
        }
        Invalidate();
    }

    private void Dismiss()
    {
        if (preview) { Close(); return; }
        Hide();
        if (gameWindow!=IntPtr.Zero) SetForegroundWindow(gameWindow);
    }

    private static bool IsGameWindow(IntPtr handle)
    {
        if (handle==IntPtr.Zero) return false;
        uint process;
        GetWindowThreadProcessId(handle,out process);
        try { using (Process p=Process.GetProcessById((int)process)) return p.ProcessName=="OAR-Win64-Shipping"||p.ProcessName=="OAR"; }
        catch (ArgumentException) { return false; }
        catch (InvalidOperationException) { return false; }
    }

    private void Practice(double nextWalk,double nextJump,bool nextProtection)
    {
        if (!snapshot.Solo) return;
        try
        {
            if (!preview)
            {
                string file=Path.Combine(bridge,"practice.tsv");
                string pending=file+".tmp";
                string[] fields={snapshot.Session, (++commandNumber).ToString(CultureInfo.InvariantCulture),
                    nextWalk.ToString(CultureInfo.InvariantCulture),nextJump.ToString(CultureInfo.InvariantCulture),nextProtection?"1":"0"};
                File.WriteAllText(pending,string.Join("\t",fields));
                if (File.Exists(file)) File.Replace(pending,file,null);
                else File.Move(pending,file);
            }
            walk=nextWalk; jump=nextJump; protection=nextProtection;
            note=preview?"Preview preset changed.":"Practice settings sent to the game.";
        }
        catch(IOException) { note="The bridge is busy. Try again."; }
        catch(UnauthorizedAccessException) { note="The bridge folder cannot be written."; }
        Invalidate();
    }

    protected override void OnPaint(PaintEventArgs e)
    {
        base.OnPaint(e);
        Graphics g=e.Graphics;
        g.SmoothingMode=SmoothingMode.AntiAlias;
        g.TextRenderingHint=System.Drawing.Text.TextRenderingHint.ClearTypeGridFit;
        buttons.Clear();
        g.Clear(Ink);
        Rounded(g,new Rectangle(8,8,184,574),18,Panel);
        Rounded(g,new Rectangle(26,28,44,44),11,Gold);
        TextAt(g,"HK",heading,Ink,34,37);
        TextAt(g,"HEIST KIT",heading,Paper,81,29);
        TextAt(g,"ONE-ARMED ROBBER",small,Muted,82,57);
        Line(g,25,90,173,90,Border);
        string[] labels={"Overview","Tracker","Practice"};
        for (int i=0;i<labels.Length;i++)
        {
            string item=labels[i];
            var bounds=new Rectangle(23,110+49*i,154,40);
            bool active=item==tab;
            Button(g,bounds,"",()=> { tab=item; note=""; },active?Mint:Panel,active?Ink:Paper);
            TabIcon(g,i,35,bounds.Y+12,active?Ink:Mint);
            TextAt(g,item,body,active?Ink:Paper,61,bounds.Y+9);
        }
        TextAt(g,snapshot.Solo?"SOLO PRACTICE":snapshot.Live?"SESSION LOCKED":"BRIDGE OFFLINE",small,snapshot.Solo?Mint:Muted,27,487);
        TextAt(g,"v1.0.0",small,Muted,27,513);
        Button(g,new Rectangle(23,538,154,30),"Close  /  F5",Dismiss,Border,Paper);
        Line(g,208,23,208,566,Border);
        if (tab=="Overview") DrawOverview(g);
        else if(tab=="Tracker") DrawTracker(g);
        else DrawPractice(g);
        if(note.Length>0) TextAt(g,note,small,Gold,231,556);
    }

    private void DrawOverview(Graphics g)
    {
        Rectangle hero=new Rectangle(227,22,706,228);
        Rounded(g,hero,16,Panel);
        if(cover!=null)
        {
            var state=g.Save();
            using(var clip=Shape(hero,16)) g.SetClip(clip);
            int cropHeight=(int)(cover.Width*hero.Height/(double)hero.Width);
            cropHeight=Math.Min(cover.Height,cropHeight);
            g.DrawImage(cover,hero,new Rectangle(0,(cover.Height-cropHeight)/2,cover.Width,cropHeight),GraphicsUnit.Pixel);
            using(var shade=new LinearGradientBrush(hero,Color.FromArgb(250,11,17,28),Color.FromArgb(0,11,17,28),0f))
                g.FillRectangle(shade,hero);
            g.Restore(state);
        }
        TextAt(g,"Heist overview",display,Paper,248,67);
        TextAt(g,snapshot.Live ? snapshot.Map : "Start a solo heist to connect",body,Mint,250,130);
        Button(g,new Rectangle(250,173,166,35),"Open bag tracker",()=>tab="Tracker",Mint,Ink);
        Metric(g,new Rectangle(227,273,224,112),"BAGS IN LEVEL",snapshot.Live?snapshot.Bags.Count.ToString():"—");
        Metric(g,new Rectangle(467,273,224,112),"BAGGED TAKE",snapshot.Live?snapshot.Value.ToString("N0"):"—");
        Metric(g,new Rectangle(706,273,227,112),"SESSION TIME",snapshot.Live?TimeSpan.FromSeconds(snapshot.Seconds).ToString(@"hh\:mm\:ss"):"—");
        Rounded(g,new Rectangle(227,409,706,120),14,Panel);
        TextAt(g,"Practice controls",heading,Paper,248,426);
        TextAt(g,"Movement, jump and damage settings for solo missions.",body,Muted,248,464);
        Button(g,new Rectangle(751,446,157,38),"Open practice",()=>tab="Practice",Border,Paper);
    }

    private void DrawTracker(Graphics g)
    {
        TextAt(g,"Bag tracker",display,Paper,229,27);
        TextAt(g,"Distance, relative map position and bag contents",body,Muted,231,79);
        var radar=new Rectangle(227,116,338,407);
        var list=new Rectangle(580,116,353,407);
        Rounded(g,radar,14,Panel);
        Rounded(g,list,14,Panel);
        TextAt(g,"Nearby layout",heading,Paper,245,135);
        TextAt(g,"World axes · top view",small,Muted,246,166);
        int cx=395,cy=328,radius=117;
        using(var p=new Pen(Border))
        {
            for(int ring=1;ring<=3;ring++)
            {
                int side=ring*78;
                g.DrawEllipse(p,cx-side/2,cy-side/2,side,side);
            }
            g.DrawLine(p,cx-radius,cy,cx+radius,cy);
            g.DrawLine(p,cx,cy-radius,cx,cy+radius);
        }
        Fill(g,new Rectangle(cx-4,cy-4,8,8),Mint);
        double scale=Math.Max(30,snapshot.Bags.Count==0?30:snapshot.Bags.Max(b=>Math.Max(Math.Abs(b.X),Math.Abs(b.Y))))/105;
        foreach(Bag bag in snapshot.Bags)
        {
            int x=cx+(int)(bag.X/scale), y=cy-(int)(bag.Y/scale);
            bool current=bag.Id==selected;
            using(var brush=new SolidBrush(current?Mint:Gold)) g.FillEllipse(brush,x-(current?7:4),y-(current?7:4),current?14:8,current?14:8);
        }
        TextAt(g,"Mint  YOU     Amber  BAG",small,Muted,247,483);
        TextAt(g,"Tracked bags",heading,Paper,598,135);
        if(snapshot.Bags.Count==0)
            TextAt(g,snapshot.Live?"No usable bags in this scene.":"Waiting for the in-game bridge.",body,Muted,599,180);
        int bagPages=Math.Max(1,(snapshot.Bags.Count+4)/5);
        bagPage=Math.Min(bagPage,bagPages-1);
        for(int i=0;i<5&&bagPage*5+i<snapshot.Bags.Count;i++)
        {
            Bag bag=snapshot.Bags[bagPage*5+i];
            int y=176+i*52;
            bool current=selected==bag.Id;
            Button(g,new Rectangle(596,y,321,44),"",()=>selected=bag.Id,current?Mint:Border,current?Ink:Paper);
            Color foreground=current?Ink:Paper;
            TextAt(g,"Bag "+(bagPage*5+i+1),body,foreground,608,y+9);
            TextAt(g,bag.Distance.ToString("0")+" m   ·   "+bag.Items+" items   ·   "+bag.Value.ToString("N0"),small,foreground,700,y+12);
        }
        Button(g,new Rectangle(597,460,69,34),"Prev",()=>bagPage=Math.Max(0,bagPage-1),Border,Paper);
        TextAt(g,(bagPage+1)+" / "+bagPages,small,Muted,727,471);
        Button(g,new Rectangle(847,460,69,34),"Next",()=>bagPage=Math.Min(bagPages-1,bagPage+1),Border,Paper);
    }

    private void DrawPractice(Graphics g)
    {
        TextAt(g,"Practice",display,Paper,229,27);
        TextAt(g,snapshot.Solo?"Solo controls apply to the current player.":"Enter a standalone mission to enable these controls.",body,Muted,231,79);
        PracticeRow(g,126,"Movement speed",walk,factor=>Practice(factor,jump,protection));
        PracticeRow(g,240,"Jump height",jump,factor=>Practice(walk,factor,protection));
        Rounded(g,new Rectangle(227,355,706,104),14,Panel);
        TextAt(g,"Damage protection",heading,Paper,247,371);
        TextAt(g,protection?"Enabled":"Off",body,Muted,247,408);
        Button(g,new Rectangle(747,386,162,36),protection?"Disable":"Enable",()=>Practice(walk,jump,!protection),protection?Mint:Border,protection?Ink:Paper);
        Button(g,new Rectangle(227,483,170,36),"Reset practice",()=>Practice(1,1,false),Border,Paper);
    }

    private void PracticeRow(Graphics g,int y,string caption,double active,Action<double> change)
    {
        Rounded(g,new Rectangle(227,y,706,96),14,Panel);
        TextAt(g,caption,heading,Paper,247,y+17);
        TextAt(g,active.ToString("0.#")+"×",body,Mint,248,y+49);
        double[] options={1,1.5,2,3};
        for(int i=0;i<options.Length;i++)
        {
            double value=options[i];
            Button(g,new Rectangle(541+i*92,y+30,78,35),value.ToString("0.#")+"×",()=>change(value),
                active==value?Mint:Border,active==value?Ink:Paper);
        }
    }

    private void Metric(Graphics g,Rectangle bounds,string label,string value)
    {
        Rounded(g,bounds,14,Panel);
        TextAt(g,label,small,Muted,bounds.X+18,bounds.Y+18);
        TextAt(g,value,display,Gold,bounds.X+17,bounds.Y+43);
    }

    private void Button(Graphics g,Rectangle bounds,string label,Action action,Color background,Color foreground)
    {
        buttons.Add(new KeyValuePair<Rectangle,Action>(bounds,action));
        Rounded(g,bounds,8,background);
        if(label.Length>0)
        {
            Size size=TextRenderer.MeasureText(g,label,body);
            TextAt(g,label,body,foreground,bounds.X+(bounds.Width-size.Width)/2,bounds.Y+(bounds.Height-size.Height)/2);
        }
    }

    protected override void OnMouseDown(MouseEventArgs e)
    {
        base.OnMouseDown(e);
        if(e.Button!=MouseButtons.Left) return;
        foreach(var button in buttons)
        {
            if(!button.Key.Contains(e.Location)) continue;
            button.Value();
            Invalidate();
            break;
        }
    }

    private static GraphicsPath Shape(Rectangle r,int radius)
    {
        var p=new GraphicsPath();
        int d=radius*2;
        p.AddArc(r.X,r.Y,d,d,180,90); p.AddArc(r.Right-d,r.Y,d,d,270,90);
        p.AddArc(r.Right-d,r.Bottom-d,d,d,0,90); p.AddArc(r.X,r.Bottom-d,d,d,90,90);
        p.CloseFigure();
        return p;
    }
    private static void Rounded(Graphics g,Rectangle r,int radius,Color color)
    { using(var p=Shape(r,radius)) using(var b=new SolidBrush(color)) g.FillPath(b,p); }
    private static void Fill(Graphics g,Rectangle r,Color color)
    { using(var b=new SolidBrush(color)) g.FillRectangle(b,r); }
    private static void Line(Graphics g,int x1,int y1,int x2,int y2,Color color)
    { using(var p=new Pen(color)) g.DrawLine(p,x1,y1,x2,y2); }
    private static void TabIcon(Graphics g,int tab,int x,int y,Color color)
    {
        using(var pen=new Pen(color,1.4f))
        {
            if(tab==0)
            {
                g.DrawRectangle(pen,x,y,15,14);
                g.DrawLine(pen,x+4,y+5,x+11,y+5);
                g.DrawLine(pen,x+4,y+9,x+11,y+9);
            }
            else if(tab==1)
            {
                g.DrawEllipse(pen,x,y,15,15);
                g.DrawEllipse(pen,x+5,y+5,5,5);
                g.DrawLine(pen,x+8,y-2,x+8,y+2);
                g.DrawLine(pen,x+13,y+8,x+17,y+8);
            }
            else
            {
                g.DrawLine(pen,x,y+3,x+15,y+3);
                g.DrawLine(pen,x,y+11,x+15,y+11);
                g.DrawLine(pen,x+5,y,x+5,y+6);
                g.DrawLine(pen,x+11,y+8,x+11,y+14);
            }
        }
    }
    private static void TextAt(Graphics g,string value,Font font,Color color,int x,int y)
    { TextRenderer.DrawText(g,value,font,new Point(x,y),color,TextFormatFlags.NoPadding|TextFormatFlags.NoPrefix); }

    protected override void Dispose(bool disposing)
    {
        if(disposing)
        {
            timer.Dispose(); if(tray!=null) tray.Dispose(); if(cover!=null) cover.Dispose(); display.Dispose(); heading.Dispose(); body.Dispose(); small.Dispose();
        }
        base.Dispose(disposing);
    }

    [DllImport("user32.dll")] private static extern short GetAsyncKeyState(int key);
    [DllImport("user32.dll")] private static extern IntPtr GetForegroundWindow();
    [DllImport("user32.dll")] private static extern bool SetForegroundWindow(IntPtr window);
    [DllImport("user32.dll")] private static extern uint GetWindowThreadProcessId(IntPtr window,out uint process);
}
