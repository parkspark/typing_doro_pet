using System;
using System.Drawing;
using System.Drawing.Imaging;
using System.Windows.Forms;

sealed class BarcodeForm : Form {
    readonly TextBox input = new TextBox { Multiline=true, WordWrap=false };
    readonly NumericUpDown scale = new NumericUpDown { Minimum=1, Maximum=5, Value=2 };
    readonly Panel panel=new Panel { AutoScroll=true, BackColor=Color.White };
    readonly PictureBox preview = new PictureBox { SizeMode=PictureBoxSizeMode.AutoSize };
    readonly Label status = new Label { AutoSize=true };
    readonly Button copy = new Button { Text="이미지 복사" };
    readonly Button save = new Button { Text="PNG 저장" };

    public BarcodeForm() {
        Text="바코드 생성기";
        Font=new Font("맑은 고딕",10);
        ClientSize=new Size(560,346);
        StartPosition=FormStartPosition.CenterScreen;
        FormBorderStyle=FormBorderStyle.FixedDialog;
        MaximizeBox=MinimizeBox=false;
        TopMost=true;
        Controls.Add(new Label { Text="CODE 128   ·   텍스트", AutoSize=true, Left=18, Top=18 });
        Controls.Add(new Label { Text="막대 폭 (px)", AutoSize=true, Left=380, Top=18 });
        scale.SetBounds(478,14,62,28);
        input.SetBounds(20,48,520,29);
        input.TabIndex=0;
        panel.SetBounds(20,90,520,158);
        panel.Controls.Add(preview);
        status.Location=new Point(18,256);
        var clear=new Button { Text="초기화" };
        clear.SetBounds(20,292,90,36);
        copy.SetBounds(302,292,116,36);
        save.SetBounds(424,292,116,36);
        Controls.AddRange(new Control[] { input,scale,panel,status,clear,copy,save });
        input.TextChanged+=delegate { RefreshBarcode(); };
        scale.ValueChanged+=delegate { RefreshBarcode(); };
        clear.Click+=delegate { input.Clear(); input.Focus(); };
        copy.Click+=delegate {
            try {
                Clipboard.SetImage(preview.Image);
                status.Text="이미지 복사 완료";
            } catch (Exception ex) { MessageBox.Show(this,ex.Message,"복사 실패"); }
        };
        save.Click+=delegate {
            using (var dialog=new SaveFileDialog { Filter="PNG 이미지|*.png", FileName="barcode.png" }) {
                if (dialog.ShowDialog(this)!=DialogResult.OK) return;
                try {
                    preview.Image.Save(dialog.FileName,ImageFormat.Png);
                    status.Text="PNG 저장 완료";
                } catch (Exception ex) { MessageBox.Show(this,ex.Message,"저장 실패"); }
            }
        };
        RefreshBarcode();
        Shown+=delegate {
            input.Focus();
            try {
                string value=Clipboard.GetText().TrimEnd('\r','\n');
                if (Valid(value)) { input.Text=value; input.SelectAll(); }
            } catch (System.Runtime.InteropServices.ExternalException) { }
        };
    }

    protected override bool ProcessCmdKey(ref Message msg, Keys key) {
        if (key!=Keys.Escape) return base.ProcessCmdKey(ref msg,key);
        Close();
        return true;
    }

    protected override void Dispose(bool disposing) {
        if (disposing && preview.Image!=null) {
            preview.Image.Dispose();
            preview.Image=null;
        }
        base.Dispose(disposing);
    }

    internal static bool Valid(string value) {
        if (value.Length==0 || value.Length>80) return false;
        foreach (char c in value) if (c<' ' || c>'~') return false;
        return true;
    }

    void RefreshBarcode() {
        string value=input.Text;
        Image old=preview.Image;
        panel.AutoScrollPosition=Point.Empty;
        preview.Location=Point.Empty;
        bool valid=Valid(value);
        preview.Image=valid ? Render(value,(int)scale.Value) : null;
        if (old!=null) old.Dispose();
        copy.Enabled=save.Enabled=valid;
        status.Text="영문, 숫자, 공백, 기호를 한 줄로 최대 80자까지 입력 가능";
        if (!valid) return;
        preview.Location=new Point(Math.Max(0,(preview.Parent.ClientSize.Width-preview.Width)/2),4);
        status.Text=preview.Width+" × "+preview.Height+" px";
        if (preview.Width>preview.Parent.ClientSize.Width)
            status.Text+="   ·   일부만 보임. 막대 폭을 줄이거나 PNG로 저장해 확인 가능";
    }

    // Code 128 symbol widths, alternating black and white, indexed by symbol value.
    static readonly string[] widths=(
        "212222 222122 222221 121223 121322 131222 122213 122312 132212 221213 " +
        "221312 231212 112232 122132 122231 113222 123122 123221 223211 221132 " +
        "221231 213212 223112 312131 311222 321122 321221 312212 322112 322211 " +
        "212123 212321 232121 111323 131123 131321 112313 132113 132311 211313 " +
        "231113 231311 112133 112331 132131 113123 113321 133121 313121 211331 " +
        "231131 213113 213311 213131 311123 311321 331121 312113 312311 332111 " +
        "314111 221411 431111 111224 111422 121124 121421 141122 141221 112214 " +
        "112412 122114 122411 142112 142211 241211 221114 413111 241112 134111 " +
        "111242 121142 121241 114212 124112 124211 411212 421112 421211 212141 " +
        "214121 412121 111143 111341 131141 114113 114311 411113 411311 113141 " +
        "114131 311141 411131 211412 211214 211232 2331112").Split(' ');

    internal static Bitmap Render(string value,int unit) {
        const int startB=104, stop=106;
        int checksum=startB;
        var symbols=new int[value.Length+3];
        symbols[0]=startB;
        for (int i=0;i<value.Length;i++) {
            symbols[i+1]=value[i]-32;
            checksum+=(i+1)*symbols[i+1];
        }
        symbols[value.Length+1]=checksum%103;
        symbols[value.Length+2]=stop;
        // Ten modules of quiet space on each side. Stop occupies 13 modules.
        var image=new Bitmap((20+11*(value.Length+2)+13)*unit,128);
        using (Graphics g=Graphics.FromImage(image)) {
            g.Clear(Color.White);
            int x=10*unit;
            foreach (int symbol in symbols) {
                bool black=true;
                foreach (char w in widths[symbol]) {
                    int width=(w-'0')*unit;
                    if (black) g.FillRectangle(Brushes.Black,x,8,width,90);
                    x+=width;
                    black=!black;
                }
            }
            using (var font=new Font("Consolas",14,GraphicsUnit.Pixel))
            using (var format=new StringFormat { Alignment=StringAlignment.Center })
                g.DrawString(value,font,Brushes.Black,image.Width/2f,102,format);
        }
        return image;
    }
}
