using System;
using System.Drawing;
using System.Windows.Forms;
using System.IO;
using System.Linq;
using System.Collections.Generic;
using System.Text.RegularExpressions;

abstract class PetTool : Form {
    protected PetTool(string title,int width,int height) {
        Text=title;
        Font=new Font("맑은 고딕",10);
        ClientSize=new Size(width,height);
        TopMost=true;
        FormBorderStyle=FormBorderStyle.FixedDialog;
        MaximizeBox=false;
        StartPosition=FormStartPosition.CenterScreen;
    }
    protected T Place<T>(T control,int x,int y,int w,int h) where T:Control {
        control.SetBounds(x,y,w,h);
        Controls.Add(control);
        return control;
    }
    protected Button ActionButton(string title,int x,int y,int w,EventHandler click) {
        var b=Place(new Button { Text=title },x,y,w,34);
        b.Click+=click;
        return b;
    }
    protected TextBox LinesBox(int y,int height) {
        return Place(new TextBox { Multiline=true,ScrollBars=ScrollBars.Both,WordWrap=false,
            MaxLength=0,AcceptsReturn=true },18,y,ClientSize.Width-36,height);
    }
    protected override bool ProcessCmdKey(ref Message msg,Keys key) {
        if(key!=Keys.Escape) return base.ProcessCmdKey(ref msg,key);
        Close();
        return true;
    }
}

sealed class SqlInForm : PetTool {
    readonly TextBox source, output;
    readonly Button copy;
    readonly Label status;
    readonly CheckBox numeric, unique, single, comma;

    public SqlInForm() : base("SQL IN절 변환기",580,478) {
        Place(new Label {Text="입력   ·   줄바꿈 또는 탭으로 구분"},18,18,340,25);
        source=LinesBox(54,130);
        ActionButton("붙여넣기",370,10,92,delegate {
            try { source.Text=Clipboard.GetText(); }
            catch(Exception ex) { MessageBox.Show(this,ex.Message,"붙여넣기 실패"); }
        });
        ActionButton("초기화",470,10,92,delegate { source.Clear(); source.Focus(); });
        unique=Option("중복 제거",18,true);
        comma=Option("쉼표로도 구분",144,false);
        numeric=Option("숫자형",306,false);
        single=Option("한 줄 출력",424,false);
        Place(new Label {Text="결과   ·   앞뒤 공백과 빈 값은 제외됨"},18,238,480,25);
        output=LinesBox(268,144);
        output.ReadOnly=true;
        output.BackColor=Color.White;
        status=Place(new Label(),18,436,410,30);
        copy=ActionButton("결과 복사",444,426,118,delegate {
            try { Clipboard.SetText(output.Text); status.Text="복사 완료"; }
            catch(Exception ex) { MessageBox.Show(this,ex.Message,"복사 실패"); }
        });
        source.TextChanged+=ConvertValues;
        ConvertValues(null,null);
    }
    CheckBox Option(string text,int x,bool initial) {
        var option=Place(new CheckBox {Text=text,Checked=initial,AutoSize=true},x,198,120,28);
        option.CheckedChanged+=ConvertValues;
        return option;
    }
    void ConvertValues(object sender,EventArgs e) {
        var parts=source.Text.Split((comma.Checked?"\r\n\t,":"\r\n\t").ToCharArray(),StringSplitOptions.RemoveEmptyEntries);
        var values=new List<string>();
        var seen=new HashSet<string>(StringComparer.Ordinal);
        foreach(string part in parts) {
            string value=part.Trim();
            if(value.Length==0 || (unique.Checked && !seen.Add(value))) continue;
            if(numeric.Checked && !Regex.IsMatch(value,@"^[+-]?[0-9]+(?:\.[0-9]+)?$")) {
                output.Clear();
                copy.Enabled=false;
                status.Text="숫자가 아닌 값이 있음. 숫자형을 해제하거나 입력 확인";
                return;
            }
            bool unicode=value.Any(c=>c>127);
            values.Add(numeric.Checked?value:(unicode?"N'":"'")+value.Replace("'","''")+"'");
        }
        copy.Enabled=values.Count>0;
        status.Text=values.Count+"개";
        output.Text=values.Count==0?"":single.Checked?"IN ("+string.Join(", ",values)+")":
            "IN (\r\n    "+string.Join(",\r\n    ",values)+"\r\n)";
    }
}

sealed class BarcodeEditor : PetTool {
    readonly TextBox name, rows;
    public string GroupName { get { return name.Text.Trim(); } }
    public string[] Codes { get; private set; }

    public BarcodeEditor(string title,string[] codes) : base("바코드 묶음 편집",580,396) {
        Place(new Label {Text="묶음 이름"},18,20,100,26);
        name=Place(new TextBox {Text=title,MaxLength=80},120,16,442,28);
        Place(new Label {Text="한 줄에 하나씩 입력. TAG와 셀은 탭으로 구분\n옵시디언 셀 적치 표는 열 제목을 포함해 붙여넣기 가능"},18,62,540,54);
        rows=LinesBox(118,176);
        rows.Text=string.Join(Environment.NewLine,codes);
        Place(new Label {Text="CODE 128  ·  영문, 숫자, 공백, 기호 각 80자 이내"},18,304,540,26);
        ActionButton("취소",350,346,100,delegate { Close(); });
        ActionButton("저장",462,346,100,delegate {
            try {
                if(GroupName.Length==0) throw new FormatException("묶음 이름을 입력해 주세요.");
                Codes=ParseRows(rows.Lines);
                DialogResult=DialogResult.OK;
            } catch(FormatException ex) { MessageBox.Show(this,ex.Message,"입력 확인"); }
        });
    }
    static string[] Columns(string line) {
        return line.Trim('|').Split('|').Select(s=>s.Trim().Trim((char)96)).ToArray();
    }
    internal static string[] ParseRows(string[] lines) {
        var result=new List<string>();
        int tag=-1,cell=-1;
        for(int i=0;i<lines.Length;i++) {
            string line=lines[i];
            if(string.IsNullOrWhiteSpace(line)) continue;
            if(result.Count==0 && tag<0 && line.TrimStart().StartsWith("|")) {
                var headers=Columns(line.Trim());
                tag=Array.IndexOf(headers,"TAG");
                cell=Array.IndexOf(headers,"적치할 셀");
                if(tag>=0 && cell>=0) continue;
                tag=-1;
            }
            string[] fields;
            if(tag>=0) {
                var parts=Columns(line.Trim());
                if(parts.All(s=>Regex.IsMatch(s,"^:?-+:?$"))) continue;
                if(parts.Length<=Math.Max(tag,cell)) throw new FormatException((i+1)+"행의 표 형식 확인 필요");
                fields=new[]{parts[tag],Regex.Replace(parts[cell],@"^\(오류 케이스 후\)\s*","")};
            } else fields=line.Split('\t');
            if(fields.Length>2 || fields.Any(s=>!BarcodeForm.Valid(s) || string.IsNullOrWhiteSpace(s)))
                throw new FormatException((i+1)+"행 확인 필요. 한 줄에 바코드 1개 또는 탭으로 구분한 2개만 입력 가능");
            result.Add(string.Join("\t",fields));
        }
        if(result.Count==0) throw new FormatException("바코드를 입력해 주세요.");
        return result.ToArray();
    }
}

sealed class BarcodeLibrary : PetTool {
    sealed class Group {
        public string FilePath,Title;
        public string[] Rows;
        public bool Star;
        public override string ToString() { return (Star?"★  ":"")+Title; }
    }
    readonly string folder;
    readonly ComboBox groups;
    readonly Button edit,delete,star,previous,next;
    readonly Label counter;
    readonly PictureBox[] pictures=new PictureBox[2];
    readonly Label[] labels=new Label[2];
    readonly int normalWidth;
    int index;
    Group Current { get { return groups.SelectedItem as Group; } }

    public BarcodeLibrary(string directory) : base("바코드 보관함",620,506) {
        folder=directory;
        groups=Place(new ComboBox {DropDownStyle=ComboBoxStyle.DropDownList},18,20,298,32);
        star=ActionButton("☆",324,16,44,delegate {
            var g=Current;
            SaveGroup(g.FilePath,g.Title,g.Rows,!g.Star);
        });
        ActionButton("새 묶음",376,16,82,delegate { Edit(null); });
        edit=ActionButton("편집",466,16,64,delegate { Edit(Current); });
        delete=ActionButton("삭제",538,16,64,delegate {
            if(MessageBox.Show(this,"‘"+Current.Title+"’ 묶음을 삭제할까요?","삭제 확인",
                MessageBoxButtons.YesNo,MessageBoxIcon.Question,MessageBoxDefaultButton.Button2)!=DialogResult.Yes) return;
            try { File.Delete(Current.FilePath); Reload(null); }
            catch(Exception ex) { MessageBox.Show(this,ex.Message,"삭제 실패"); }
        });
        for(int i=0;i<2;i++) {
            labels[i]=Place(new Label(),18,68+188*i,584,26);
            var panel=Place(new Panel {AutoScroll=true,BackColor=Color.White},18,96+188*i,584,152);
            pictures[i]=new PictureBox {SizeMode=PictureBoxSizeMode.AutoSize};
            panel.Controls.Add(pictures[i]);
        }
        previous=ActionButton("← 이전",18,454,108,delegate { MoveBy(-1); });
        next=ActionButton("다음 →",494,454,108,delegate { MoveBy(1); });
        counter=Place(new Label {TextAlign=ContentAlignment.MiddleCenter},130,454,360,34);
        normalWidth=ClientSize.Width;
        next.Anchor=AnchorStyles.Top|AnchorStyles.Right;
        counter.Anchor|=AnchorStyles.Right;
        foreach(var picture in pictures) picture.Parent.Anchor|=AnchorStyles.Right;
        groups.SelectedIndexChanged+=delegate { index=0; Display(); };
        Shown+=delegate { Reload(null); };
    }
    void Reload(string selected) {
        var list=new List<Group>();
        int skipped=0;
        try {
            if(Directory.Exists(folder)) foreach(string path in Directory.GetFiles(folder,"*.tsv")) {
                try {
                    var lines=File.ReadAllLines(path);
                    if(lines.Length<3) throw new FormatException();
                    list.Add(new Group {FilePath=path,Title=lines[0],Star=lines[1]=="1",
                        Rows=BarcodeEditor.ParseRows(lines.Skip(2).ToArray())});
                } catch(FormatException) { skipped++; }
            }
        } catch(Exception ex) { MessageBox.Show(this,ex.Message,"불러오기 실패"); }
        groups.Items.Clear();
        foreach(var g in list.OrderByDescending(x=>x.Star).ThenBy(x=>x.Title)) groups.Items.Add(g);
        if(list.Count>0) groups.SelectedItem=list.Find(g=>g.FilePath==selected)??groups.Items[0];
        index=0;
        Display();
        if(skipped>0) MessageBox.Show(this,"형식 오류로 제외된 묶음 "+skipped+"개\n"+folder);
    }
    void Edit(Group group) {
        using(var editor=new BarcodeEditor(group==null?"":group.Title,group==null?new string[0]:group.Rows)) {
            if(editor.ShowDialog(this)!=DialogResult.OK) return;
            string path=group==null?Path.Combine(folder,Guid.NewGuid().ToString("N")+".tsv"):group.FilePath;
            SaveGroup(path,editor.GroupName,editor.Codes,group!=null && group.Star);
        }
    }
    [System.Runtime.InteropServices.DllImport("kernel32.dll",CharSet=System.Runtime.InteropServices.CharSet.Unicode,SetLastError=true)]
    static extern bool MoveFileEx(string source,string target,int flags);
    void SaveGroup(string path,string title,string[] rows,bool favorite) {
        string temp=path+"."+Guid.NewGuid().ToString("N")+".tmp";
        try {
            Directory.CreateDirectory(folder);
            File.WriteAllLines(temp,new[]{title,favorite?"1":"0"}.Concat(rows));
            const int ReplaceExisting=1;
            if(!MoveFileEx(temp,path,ReplaceExisting))
                throw new System.ComponentModel.Win32Exception(System.Runtime.InteropServices.Marshal.GetLastWin32Error());
            Reload(path);
        } catch(Exception ex) {
            try { File.Delete(temp); } catch(IOException) {} catch(UnauthorizedAccessException) {}
            MessageBox.Show(this,ex.Message,"저장 실패");
        }
    }
    void Display() {
        var group=Current;
        star.Enabled=edit.Enabled=delete.Enabled=group!=null;
        star.Text=group!=null && group.Star?"★":"☆";
        previous.Enabled=index>0;
        next.Enabled=group!=null && index+1<group.Rows.Length;
        counter.Text=group==null?"새 묶음으로 시작":(index+1)+" / "+group.Rows.Length;
        var codes=group==null?new string[0]:group.Rows[index].Split('\t');
        int required=group==null?0:group.Rows.Max(row=>row.Split('\t').Max(code=>55+11*code.Length));
        var area=Screen.FromControl(this).WorkingArea;
        int available=area.Width-(Width-ClientSize.Width);
        int target=Math.Max(normalWidth,Math.Min(available,required+36));
        if(ClientSize.Width!=target) {
            ClientSize=new Size(target,ClientSize.Height);
            Left=Math.Max(area.Left,Math.Min(Left,area.Right-Width));
        }
        for(int i=0;i<2;i++) {
            var pic=pictures[i];
            var panel=(Panel)pic.Parent;
            panel.AutoScrollPosition=Point.Empty;
            pic.Location=Point.Empty;
            if(pic.Image!=null) { pic.Image.Dispose(); pic.Image=null; }
            labels[i].Text="";
            panel.Visible=i<codes.Length;
            if(i>=codes.Length) continue;
            string code=codes[i];
            int modules=55+11*code.Length;
            int unit=Math.Max(1,Math.Min(3,panel.Width/modules));
            pic.Image=BarcodeForm.Render(code,unit);
            pic.Location=new Point(Math.Max(0,(panel.Width-pic.Width)/2),2);
            labels[i].Text=(codes.Length==1?"바코드":i==0?"1   TAG":"2   셀")+
                (pic.Width>panel.Width?"   ·   일부만 표시됨. 짧은 값으로 변경 필요":"");
        }
        if(group==null) labels[0].Text="‘새 묶음’을 눌러 바코드 목록이나 셀 적치 표를 붙여넣으세요.";
    }
    void MoveBy(int delta) {
        if(Current==null || index+delta<0 || index+delta>=Current.Rows.Length) return;
        index+=delta;
        Display();
    }
    protected override bool ProcessCmdKey(ref Message msg,Keys key) {
        if(!groups.DroppedDown && (key==Keys.Left || key==Keys.Right)) {
            MoveBy(key==Keys.Left?-1:1);
            return true;
        }
        return base.ProcessCmdKey(ref msg,key);
    }
    protected override void Dispose(bool disposing) {
        if(disposing) foreach(var pic in pictures)
            if(pic!=null && pic.Image!=null) pic.Image.Dispose();
        base.Dispose(disposing);
    }
}
