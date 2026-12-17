using System;
using System.Drawing;
using System.Drawing.Imaging;
using System.Drawing.Drawing2D;
using System.Diagnostics;
using System.IO;
using System.Reflection;
using System.Runtime.InteropServices;
using System.Windows.Forms;

sealed class Dororong : Form {
    static readonly string[] names = ("고개 들기|윙크|앞발 들기|오른쪽 풀 흔들기|앞발 바꾸기|왼쪽 풀 흔들기|빼꼼 등장|입 오물거리기|강아지풀 따라보기|앞발 뻗기|뒤로 폴짝|양발 들기|몸 들썩이기|고개 까딱이기|뒤돌기|달리기|멀어지기|내려다보기|고개 기울이기|미소 짓기").Split('|');
    const int All = (1 << 20)-1;
    readonly Stopwatch clock = Stopwatch.StartNew();
    readonly Timer timer = new Timer();
    readonly string settings;
    int mask = All, current = -1, frame, count, idle = 1000;
    readonly Motion motion = new Motion();
    long last = -10000, previous;
    double speed, phase;
    bool fast, paused, dragging;
    Point anchor;
    Stream stream;
    Image gif;
    ToolStripMenuItem pause;
    protected override CreateParams CreateParams {
        get {
            const int WS_EX_TOOLWINDOW = 0x00000080;
            var parameters = base.CreateParams;
            parameters.ExStyle |= WS_EX_TOOLWINDOW;
            return parameters;
        }
    }
    [StructLayout(LayoutKind.Sequential)]
    struct Device { public ushort page, usage; public uint flags; public IntPtr window; }
    [DllImport("user32.dll",SetLastError=true)]
    static extern bool RegisterRawInputDevices(Device[] devices,uint count,uint size);
    [DllImport("user32.dll")]
    static extern uint GetRawInputData(IntPtr input,uint command,IntPtr data,ref uint size,uint headerSize);

    Dororong(string path) {
        settings = path;
        Text = "도로롱 타이핑펫";
        FormBorderStyle = FormBorderStyle.None;
        ShowInTaskbar = false;
        TopMost = DoubleBuffered = true;
        StartPosition = FormStartPosition.Manual;
        BackColor = TransparencyKey = Color.Lime;
        int size = 210;
        try {
            if(File.Exists(path)) {
                string[] parts = File.ReadAllText(path).Split(',');
                int m = int.Parse(parts[0]), i = int.Parse(parts[1]), s = int.Parse(parts[2]);
                if(m >= 0 && m <= All) mask=m;
                if(i==500 || i==1000 || i==2000) idle=i;
                if(s==140 || s==210 || s==280 || s==350) size=s;
            }
        } catch(Exception) { /* Invalid or inaccessible settings leave defaults in place. */ }
        ClientSize = new Size(size,size);
        Rectangle area = Screen.PrimaryScreen.WorkingArea;
        Location = new Point(area.Right-size-24,area.Bottom-size-16);
        ContextMenuStrip menu = new ContextMenuStrip();
        var preferences = new ToolStripMenuItem("환경설정");
        var options = preferences.DropDownItems;
        options.Add("애니메이션 선택…",null,Choose);
        options.Add("다음 동작",null,delegate { if(mask!=0) { Next(); Schedule(); } });
        pause = new ToolStripMenuItem("일시 정지");
        pause.Click += delegate { paused=!paused; pause.Text=paused?"다시 시작":"일시 정지"; Schedule(); };
        options.Add(pause);
        options.Add(new ToolStripSeparator());
        ToolStripMenuItem speed = new ToolStripMenuItem("대기 속도");
        foreach(int interval in new int[]{500,1000,2000}) {
            var item = new ToolStripMenuItem((interval/1000.0).ToString("0.#")+"초에 한 프레임");
            item.Click += delegate { idle=interval; Schedule(); Save(); };
            item.Tag=interval;
            speed.DropDownItems.Add(item);
        }
        speed.DropDownOpening += delegate { foreach(ToolStripMenuItem it in speed.DropDownItems) it.Checked=(int)it.Tag==idle; };
        options.Add(speed);
        var sizes = new ToolStripMenuItem("크기");
        foreach(int n in new int[]{140,210,280,350}) {
            var item=new ToolStripMenuItem(n+" px");
            item.Click += delegate {
                Rectangle r=Screen.FromControl(this).WorkingArea;
                Bounds=new Rectangle(Math.Max(r.Left,Right-n),Math.Max(r.Top,Bottom-n),n,n);
                Save();
            };
            item.Tag=n; sizes.DropDownItems.Add(item);
        }
        sizes.DropDownOpening += delegate { foreach(ToolStripMenuItem it in sizes.DropDownItems) it.Checked=(int)it.Tag==Width; };
        options.Add(sizes);
        var tools = new ToolStripMenuItem("편의 기능");
        tools.DropDownItems.Add("바코드 생성기…", null, delegate { OpenTool(() => new BarcodeForm()); });
        tools.DropDownItems.Add("바코드 보관함…", null, delegate {
            OpenTool(() => new BarcodeLibrary(Path.Combine(Path.GetDirectoryName(settings),"barcodes")));
        });
        tools.DropDownItems.Add(new ToolStripSeparator());
        tools.DropDownItems.Add("SQL IN절 변환기…", null, delegate { OpenTool(() => new SqlInForm()); });
        menu.Items.Add(tools);
        menu.Items.Add(preferences);
        menu.Items.Add(new ToolStripSeparator());
        menu.Items.Add("종료",null,delegate { Close(); });
        ContextMenuStrip=menu;
        Next();
        timer.Tick += delegate { Tick(clock.ElapsedMilliseconds); };
        Shown += delegate {
            Device d = new Device {page=1,usage=6,flags=0x100,window=Handle};
            if(!RegisterRawInputDevices(new[]{d},1,(uint)Marshal.SizeOf(d)))
                MessageBox.Show(this,"키보드 입력 감지에 실패했음. 대기 속도로만 재생됨.");
            Schedule();
        };
    }
    void OpenTool<T>(Func<T> create) where T : Form {
        foreach (Form window in OwnedForms) {
            if (!(window is T)) continue;
            if (window.WindowState==FormWindowState.Minimized) window.WindowState=FormWindowState.Normal;
            window.Activate();
            return;
        }
        create().Show(this);
    }
    void Save() {
        try {
            Directory.CreateDirectory(Path.GetDirectoryName(settings));
            File.WriteAllText(settings,mask+","+idle+","+Width);
        } catch(Exception e) { MessageBox.Show(this,"설정 저장 실패\n"+e.Message); }
    }
    void Choose(object sender, EventArgs e) {
        using(Form dialog=new Form()) {
            dialog.Text="도로롱  ·  애니메이션 선택";
            dialog.StartPosition=FormStartPosition.CenterScreen;
            dialog.FormBorderStyle=FormBorderStyle.FixedDialog;
            dialog.MaximizeBox=dialog.MinimizeBox=false;
            dialog.TopMost=true;
            dialog.Font=new Font("Malgun Gothic",10);
            dialog.ClientSize=new Size(490,462);
            dialog.Controls.Add(new Label {Text="체크한 동작만 번호순으로 반복함. 모두 끄면 현재 화면에서 멈춤.",AutoSize=true,Left=16,Top=15});
            var checks=new CheckBox[names.Length];
            for(int j=0;j<checks.Length;j++) {
                checks[j]=new CheckBox { Text=(j+1).ToString("00")+"   "+names[j],Checked=(mask&(1<<j))!=0,
                    Left=22+(j/10)*230,Top=51+(j%10)*34,Width=222,Height=30 };
                dialog.Controls.Add(checks[j]);
            }
            Button on=new Button {Text="전체 선택",Left=15},off=new Button {Text="전체 해제",Left=115},
                ok=new Button {Text="적용",Left=285,DialogResult=DialogResult.OK},
                cancel=new Button {Text="취소",Left=385,DialogResult=DialogResult.Cancel};
            foreach(var b in new[]{on,off,ok,cancel}) { b.SetBounds(b.Left,406,90,36); dialog.Controls.Add(b); }
            on.Click+=delegate { foreach(var c in checks) c.Checked=true; };
            off.Click+=delegate { foreach(var c in checks) c.Checked=false; };
            dialog.AcceptButton=ok; dialog.CancelButton=cancel;
            if(dialog.ShowDialog(this)==DialogResult.OK) {
                int m=0;
                for(int j=0;j<checks.Length;j++) if(checks[j].Checked) m|=1<<j;
                ApplyMask(m); Save();
            }
        }
    }
    void ApplyMask(int m) {
        mask=m;
        if(mask!=0 && (mask&(1<<current))==0) Next();
        Schedule();
    }
    void Next() {
        int next=current;
        if(mask==0) next=0;
        else do { next=(next+1)%names.Length; } while((mask&(1<<next))==0);
        if(next!=current) {
            if(gif!=null) gif.Dispose();
            if(stream!=null) stream.Dispose();
            current=next;
            stream=Assembly.GetExecutingAssembly().GetManifestResourceStream("pet"+current);
            gif=Image.FromStream(stream);
            count=gif.GetFrameCount(FrameDimension.Time);
        }
        frame=0;
        motion.Push(gif,0);
        motion.Push(gif,1);
        motion.Estimate();
        phase=0;
        motion.Render(0);
        Invalidate();
    }
    double Target(long now) { return now-last>=550 ? 1000.0/idle : (fast?31.25:20); }
    void Schedule() {
        timer.Stop();
        last=-10000; fast=false;
        previous=clock.ElapsedMilliseconds;
        speed=Target(previous);
        if(!paused && mask!=0) { timer.Interval=15; timer.Start(); }
    }
    void Press(long now) {
        if(paused || mask==0) return;
        fast=now-last<170;
        last=now;
    }
    void Advance() {
        if(++frame>=count) { Next(); return; }
        motion.Push(gif,(frame+1)%count);
        motion.Estimate();
    }
    void Tick(long now) {
        if(paused || mask==0 || now<=previous) return;
        double dt=Math.Min(now-previous,80)/1000.0;
        previous=now;
        double target=Target(now);
        double tau=target>speed ? 0.065 : 0.195;
        double easing=1-Math.Exp(-dt/tau);
        double position=phase+target*dt+(speed-target)*tau*easing;
        speed+=(target-speed)*easing;
        while(position>=1) { position-=1; Advance(); }
        phase=position;
        motion.Render(phase);
        Invalidate();
    }
    protected override void WndProc(ref Message m) {
        if(m.Msg==0xFF && !paused && mask!=0) {
            // Only inspect the key release flag. No key identity or text is stored.
            uint header=(uint)(8+2*IntPtr.Size), bytes=header+16;
            IntPtr data=Marshal.AllocHGlobal((int)bytes);
            try {
                if(GetRawInputData(m.LParam,0x10000003,data,ref bytes,header)==header+16 &&
                   (Marshal.ReadInt16(data,(int)header+2)&1)==0) Press(clock.ElapsedMilliseconds);
            } finally { Marshal.FreeHGlobal(data); }
        }
        base.WndProc(ref m);
    }
    protected override void OnPaint(PaintEventArgs e) {
        if(gif==null) return;
        e.Graphics.InterpolationMode=InterpolationMode.NearestNeighbor;
        e.Graphics.PixelOffsetMode=PixelOffsetMode.Half;
        e.Graphics.DrawImage(motion.Output,ClientRectangle);
    }
    protected override void OnMouseDown(MouseEventArgs e) {
        if(e.Button==MouseButtons.Left) { anchor=e.Location; Capture=dragging=true; }
        base.OnMouseDown(e);
    }
    protected override void OnMouseMove(MouseEventArgs e) {
        if(dragging && Capture) Location=new Point(Cursor.Position.X-anchor.X,Cursor.Position.Y-anchor.Y);
        base.OnMouseMove(e);
    }
    protected override void OnMouseUp(MouseEventArgs e) {
        Capture=dragging=false; base.OnMouseUp(e);
    }
    protected override void Dispose(bool disposing) {
        if(disposing) {
            timer.Dispose();
            motion.Dispose();
            if(gif!=null) gif.Dispose();
            if(stream!=null) stream.Dispose();
        }
        base.Dispose(disposing);
    }
    static int Test() {
        string dir=Path.Combine(Path.GetTempPath(),Guid.NewGuid().ToString());
        string path=Path.Combine(dir,"test.txt");
        try {
            using(var p=new Dororong(path)) {
                int total=0;
                for(int i=0;i<20;i++) {
                    if(p.current!=i) return 1;
                    total+=p.count;
                    for(int j=1;j<p.count;j++) { p.motion.Render(0.5); p.Advance(); }
                    p.Advance();
                }
                if(total!=1402 || p.current!=0) return 2;
                p.ApplyMask(0); p.Press(500); p.Tick(600);
                if(p.frame!=0 || p.timer.Enabled) return 3;
                p.ApplyMask(2|16); if(p.current!=1) return 4;
                p.Next(); if(p.current!=4) return 5;
                p.Next(); if(p.current!=1) return 6;
                p.Press(100); if(p.Target(100)!=20) return 7;
                p.Press(200); if(p.Target(200)!=31.25 || p.Target(751)!=1) return 8;
                p.previous=200;
                p.Tick(230);
                if(p.speed<=1 || p.speed>=31.25 || p.phase<=0 || p.phase>=1) return 17;
                for(int time=245;time<=755;time+=15) p.Tick(time);
                if(p.speed<25 || p.speed>=31.25) return 18;
                for(int time=770;time<=2300;time+=15) p.Tick(time);
                if(Math.Abs(p.speed-1)>0.02) return 19;
                p.idle=2000; p.Save();
            }
            using(var p=new Dororong(path)) {
                if(p.mask!=18 || p.current!=1 || p.idle!=2000) return 9;
                p.ApplyMask(16); p.Next(); if(p.current!=4) return 10;
                p.Opacity=0;
                p.Show(); Application.DoEvents();
                if(!p.timer.Enabled) return 11;
                p.idle=500; p.Schedule();
                long start=p.clock.ElapsedMilliseconds;
                while(p.frame==0 && p.clock.ElapsedMilliseconds-start<1500) {
                    Application.DoEvents(); System.Threading.Thread.Sleep(5);
                }
                if(p.frame!=1 || p.clock.ElapsedMilliseconds-start<480) return 12;
                p.Press(p.clock.ElapsedMilliseconds);
                start=p.clock.ElapsedMilliseconds;
                while(p.clock.ElapsedMilliseconds-start<350) {
                    Application.DoEvents(); System.Threading.Thread.Sleep(5);
                }
                if(p.frame<5) return 13;
                p.pause.PerformClick();
                if(p.timer.Enabled) return 14;
                p.pause.PerformClick();
                if(!p.timer.Enabled) return 15;
                using(var click=new Timer()) {
                    click.Interval=100;
                    click.Tick+=delegate {
                        if(p.OwnedForms.Length==0) return;
                        click.Stop();
                        Form dialog=p.OwnedForms[0];
                        dialog.Opacity=0;
                        foreach(Control c in dialog.Controls)
                            if(c is Button && c.Text=="전체 해제") ((Button)c).PerformClick();
                        foreach(Control c in dialog.Controls)
                            if(c is CheckBox && c.Text.StartsWith("20 ")) ((CheckBox)c).Checked=true;
                        dialog.AcceptButton.PerformClick();
                    };
                    click.Start();
                    p.Choose(null,EventArgs.Empty);
                    if(p.current!=19 || p.mask!=(1<<19)) return 16;
                }
                p.Close();
            }
            return 0;
        } finally { if(File.Exists(path)) File.Delete(path); if(Directory.Exists(dir)) Directory.Delete(dir); }
    }
    [STAThread]
    static int Main(string[] args) {
        Application.EnableVisualStyles();
        if(args.Length>0 && args[0]=="--test") return Test();
        string path=Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData),"DororongTypingPet","settings.txt");
        using(var pet=new Dororong(path)) Application.Run(pet);
        return 0;
    }
}
