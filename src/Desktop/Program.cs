using System;
using System.IO;
using System.IO.Compression;
using System.Collections.Generic;
using System.Linq;
using System.Text;
using System.Text.Json;
using System.Text.RegularExpressions;
using System.Drawing;
using System.Windows.Forms;
using System.Threading.Tasks;
namespace SkinAdapter {

public class Program:Form {
    string root;
    Label location=new Label();
    DataGridView grid=new DataGridView();
    TextBox details=new TextBox();
    List<string> paths=new List<string>();
    FlowLayoutPanel buttons=new FlowLayoutPanel();
    Color panel=Color.FromArgb(34,42,55),accent=Color.FromArgb(119,227,195);
    static string FindRoot(string path){
        for(var dir=new DirectoryInfo(path);dir!=null;dir=dir.Parent)
            foreach(string sub in new[]{"","Launcher/App/Data","黑夜君临/Launcher/App/Data"}){
                string data=Path.Combine(dir.FullName,sub);
                if(File.Exists(Path.Combine(data,"Runtime/release-version.json")))return Path.GetFullPath(data);
            }
        return null;
    }
    static string[] Sources(string folder){
        return Directory.GetFileSystemEntries(folder).Where(f=>Directory.Exists(f)||Regex.IsMatch(f,@"\.(zip|dcx)$",RegexOptions.IgnoreCase)).ToArray();
    }
    static string Summary(Package p){
        return p.Parts.Count()+" 部件文件  ·  "+p.Depth+" 层 ZIP  ·  跳过 "+p.Programs+" 个程序";
    }
    [STAThread] public static int Main(string[] args){
        try{
            if(args.Length>0&&args[0]=="check"){
                Console.OutputEncoding=Encoding.UTF8;
                string data=FindRoot(args[1]);IO.Require(data!=null,"请指定基米包目录");
                var plan=new Plan(data);
                Console.WriteLine(plan.Version+" / 已登记 "+plan.Installed().Length);
                foreach(string path in args.Skip(2)){
                    var pkg=Package.Inspect(path);
                    Console.WriteLine(pkg.Name+" "+pkg.Source+" "+pkg.Kind+" "+Summary(pkg)+" "+Adapter.Prepare(plan,pkg));
                }
                Console.WriteLine("待写入 "+plan.Changes.Count()+" 项");
                return 0;
            }
            Application.SetHighDpiMode(HighDpiMode.SystemAware);
            Application.EnableVisualStyles();
            var form=new Program();
            if(args.Length>0&&args[0]=="preview-ui"){
                form.AllowDrop=false;
                form.Opacity=0;form.ShowInTaskbar=false;
                form.Show();
                form.LoadPaths(args.Skip(2).ToArray());
                while(!form.Enabled){Application.DoEvents();System.Threading.Thread.Sleep(10);}
                Application.DoEvents();
                using(var image=new Bitmap(form.Width,form.Height)){
                    form.DrawToBitmap(image,new Rectangle(Point.Empty,form.Size));image.Save(args[1]);
                }
                return 0;
            }
            form.Shown+=delegate{form.LoadPaths(args);};
            Application.Run(form);return 0;
        }catch(Exception ex){
            if(args.Length==0)MessageBox.Show(ex.Message);
            else Console.Error.WriteLine(ex);
            return 1;
        }
    }
    DataGridView installed=new DataGridView();
    Label activeTitle=new Label(),pendingTitle=new Label();
    Dictionary<string,string> prints=new Dictionary<string,string>();
    class Item {
        public string Name,Path,Info,Summary,Print;
        public JsonElement Record;
        public bool Active;
    }
    public Program(){
        Text="Skin Adapter for Hachimi    /    0.3.0 alpha";
        BackColor=Color.FromArgb(19,25,35);ForeColor=Color.WhiteSmoke;
        Font=new Font("Microsoft YaHei UI",10);ClientSize=new Size(1020,616);
        MinimumSize=new Size(1020,630);StartPosition=FormStartPosition.CenterScreen;
        var header=new Label{Text="基米包皮肤适配器",Font=new Font(Font.FontFamily,18,FontStyle.Bold),AutoSize=true,Location=new Point(22,19)};
        location.SetBounds(26,62,960,25);location.ForeColor=Color.LightSteelBlue;location.AutoEllipsis=true;
        buttons.SetBounds(544,20,460,45);buttons.Anchor=AnchorStyles.Right|AnchorStyles.Top;
        ButtonOf("更换目录",PickRoot);ButtonOf("刷新列表",()=>LoadPaths(new string[0]));
        ButtonOf("还原上次",()=>ProcessPlan(true));ButtonOf("导出报告",Report);
        var drop=new Label{Text="＋     拖入皮肤包或点击选择文件      ·      ZIP / DCX / 文件夹",BackColor=panel,ForeColor=accent,TextAlign=ContentAlignment.MiddleCenter,Cursor=Cursors.Hand};
        drop.SetBounds(26,98,968,66);drop.Anchor|=AnchorStyles.Right;drop.Click+=delegate{Choose();};
        var columns=new TableLayoutPanel{ColumnCount=2,RowCount=1,Anchor=AnchorStyles.Top|AnchorStyles.Left|AnchorStyles.Bottom|AnchorStyles.Right};
        columns.SetBounds(16,178,988,380);
        columns.ColumnStyles.Add(new ColumnStyle(SizeType.Percent,50));
        columns.ColumnStyles.Add(new ColumnStyle(SizeType.Percent,50));
        columns.Controls.Add(Section(installed,activeTitle,true),0,0);
        columns.Controls.Add(Section(grid,pendingTitle,false),1,0);
        details.SetBounds(26,568,968,40);details.Multiline=true;details.ReadOnly=true;details.BorderStyle=BorderStyle.None;
        details.BackColor=BackColor;details.ForeColor=Color.LightSteelBlue;
        details.Anchor=AnchorStyles.Bottom|AnchorStyles.Left|AnchorStyles.Right;
        Controls.AddRange(new Control[]{header,location,drop,buttons,columns,details});
        root=FindRoot(AppContext.BaseDirectory);
        try{AllowDrop=true;}catch(InvalidOperationException){drop.Text="点击选择文件";}
        DragEnter+=delegate(object o,DragEventArgs e){if(e.Data.GetDataPresent(DataFormats.FileDrop))e.Effect=DragDropEffects.Copy;};
        DragDrop+=delegate(object o,DragEventArgs e){LoadPaths((string[])e.Data.GetData(DataFormats.FileDrop));};
    }
    Panel Section(DataGridView table,Label title,bool left){
        var box=new Panel{Dock=DockStyle.Fill,Margin=new Padding(10,0,10,0)};
        title.Font=new Font(Font.FontFamily,13,FontStyle.Bold);
        title.SetBounds(0,14,205,32);
        var actions=new FlowLayoutPanel{Dock=DockStyle.Bottom,Height=52,FlowDirection=FlowDirection.RightToLeft,Padding=new Padding(0,8,0,0)};
        if(left)ButtonOf("修复已装",()=>ProcessPlan(false),false,actions);
        else{ButtonOf("安装所选",InstallSelected,true,actions);ButtonOf("选择文件夹",PickSkin,false,actions);}
        box.Controls.Add(title);
        box.Padding=new Padding(0,56,0,0);
        table.Dock=DockStyle.Fill;table.BackgroundColor=panel;table.BorderStyle=BorderStyle.None;
        table.AllowUserToAddRows=false;table.AllowUserToDeleteRows=false;table.AllowUserToResizeRows=false;
        table.ReadOnly=true;table.MultiSelect=false;table.RowHeadersVisible=false;
        table.SelectionMode=DataGridViewSelectionMode.FullRowSelect;
        table.CellBorderStyle=DataGridViewCellBorderStyle.SingleHorizontal;table.GridColor=BackColor;
        table.EnableHeadersVisualStyles=false;table.ColumnHeadersHeight=36;table.RowTemplate.Height=46;
        table.ColumnHeadersBorderStyle=DataGridViewHeaderBorderStyle.None;
        table.ColumnHeadersDefaultCellStyle.BackColor=Color.FromArgb(43,54,70);
        table.ColumnHeadersDefaultCellStyle.ForeColor=Color.LightSteelBlue;
        table.DefaultCellStyle.BackColor=panel;table.DefaultCellStyle.ForeColor=ForeColor;
        table.DefaultCellStyle.SelectionBackColor=Color.FromArgb(36,76,84);
        if(left)table.Columns.Add(new DataGridViewCheckBoxColumn{Name="toggle",HeaderText="启用",Width=60});
        table.Columns.Add("name","皮肤名称");table.Columns["name"].AutoSizeMode=DataGridViewAutoSizeColumnMode.Fill;
        table.Columns.Add("state","状态");table.Columns["state"].Width=88;
        table.Columns.Add(new DataGridViewLinkColumn{Name="info",HeaderText="",Width=92,Text="详细信息",UseColumnTextForLinkValue=true,
            LinkColor=accent,ActiveLinkColor=Color.White,TrackVisitedState=false,LinkBehavior=LinkBehavior.HoverUnderline});
        foreach(DataGridViewColumn c in table.Columns){
            c.SortMode=DataGridViewColumnSortMode.NotSortable;
            if(c.Name=="name"){c.DefaultCellStyle.Padding=new Padding(10,0,0,0);c.HeaderCell.Style.Padding=c.DefaultCellStyle.Padding;}
            else c.HeaderCell.Style.Alignment=c.DefaultCellStyle.Alignment=DataGridViewContentAlignment.MiddleCenter;
        }
        table.CellContentClick+=delegate(object sender,DataGridViewCellEventArgs e){
            if(e.RowIndex<0||e.ColumnIndex<0)return;
            var item=(Item)table.Rows[e.RowIndex].Tag;
            string key=table.Columns[e.ColumnIndex].Name;
            if(key=="toggle")Toggle(item);
            if(key=="info")ShowInfo(item);
        };
        table.KeyDown+=delegate(object sender,KeyEventArgs e){
            if(table.CurrentRow==null)return;
            if(left&&e.KeyCode==Keys.Space){e.SuppressKeyPress=true;Toggle((Item)table.CurrentRow.Tag);}
            if(e.KeyCode==Keys.Enter){e.SuppressKeyPress=true;ShowInfo((Item)table.CurrentRow.Tag);}
        };
        box.Controls.Add(table);box.Controls.Add(actions);
        return box;
    }
    void ShowInfo(Item item){
        using(var dialog=new Form{Text="详细信息",ClientSize=new Size(596,375),BackColor=BackColor,ForeColor=ForeColor,Font=Font,StartPosition=FormStartPosition.CenterParent,MinimizeBox=false,MaximizeBox=false,FormBorderStyle=FormBorderStyle.FixedDialog}){
            dialog.Controls.Add(new Label{Text=item.Name,Font=new Font(Font.FontFamily,15,FontStyle.Bold),ForeColor=accent,AutoEllipsis=true,Bounds=new Rectangle(20,18,554,38)});
            dialog.Controls.Add(new TextBox{Text=item.Info,ReadOnly=true,Multiline=true,ScrollBars=ScrollBars.Vertical,Bounds=new Rectangle(20,66,556,288),BackColor=panel,ForeColor=ForeColor,BorderStyle=BorderStyle.None});
            dialog.ShowDialog(this);
        }
    }
    async void Toggle(Item item){
        if(!Enabled)return;
        bool refresh=false;
        try{
            if(item.Active&&MessageBox.Show(this,"停用「"+item.Name+"」将暂存模型并保留原槽位。请先换下该皮肤并退出游戏和启动器。语音和骨架配置会保留。\r\n\r\n确认停用？","停用皮肤",MessageBoxButtons.OKCancel,MessageBoxIcon.Information,MessageBoxDefaultButton.Button2)!=DialogResult.OK)return;
            Enabled=false;details.Text="正在备份并更新登记…";
            await Task.Run(()=>{var plan=new Plan(root);plan.Toggle(item.Record,!item.Active);plan.Commit();});
            refresh=true;
        }catch(Exception ex){MessageBox.Show(this,ex.Message,"未能切换");}
        finally{Enabled=true;if(refresh)LoadPaths(new string[0]);}
    }
    void ButtonOf(string text,Action action,bool main=false,FlowLayoutPanel target=null){
        var b=new Button{Text=text,FlatStyle=FlatStyle.Flat,Width=106,Height=39,Cursor=Cursors.Hand,
            BackColor=main?accent:panel,ForeColor=main?BackColor:ForeColor};
        b.FlatAppearance.BorderSize=0;
        b.Click+=delegate{try{action();}catch(Exception e){details.Text=e.Message;}};
        (target??buttons).Controls.Add(b);
    }
    void PickRoot(){
        using(var f=new FolderBrowserDialog())if(f.ShowDialog()==DialogResult.OK){
            root=FindRoot(f.SelectedPath);paths.Clear();prints.Clear();LoadPaths(new string[0]);
        }
    }
    void PickSkin(){
        using(var f=new FolderBrowserDialog())if(f.ShowDialog()==DialogResult.OK)LoadPaths(new[]{f.SelectedPath});
    }
    void Choose(){
        using(var f=new OpenFileDialog{Multiselect=true,Filter="皮肤资源|*.zip;*.dcx"})
            if(f.ShowDialog()==DialogResult.OK)LoadPaths(f.FileNames);
    }
    Item Inspect(string path,Item[] known){
        var pkg=Package.Inspect(path);
        var plan=new Plan(root);
        string print=null;
        if(known.Any(k=>k.Record.Num("source").ToString()==pkg.Source)){
            var id=pkg.Identity;
            if(!prints.TryGetValue(id,out print)){
                print=NativeImport.Fingerprint(plan,pkg);
                prints[id]=print;
            }
        }
        var match=known.FirstOrDefault(k=>k.Print==print);
        string result="可安装";
        string explanation="安装时由基米包分配槽位。";
        if(match!=null){
            result=match.Active?"已启用":"已停用";
            try{
                if(match.Active){
                    explanation=Adapter.Prepare(plan,pkg);
                    if(plan.Changes.Any())explanation+="\r\n待修复\r\n"+string.Join("\r\n",plan.Changes);
                    else explanation+="\r\n没有待写入项目。";
                }else explanation="模型已暂存，重新勾选可恢复。";
            }catch(Exception e){explanation=e.Message;}
        }
        return new Item{Name=pkg.Name,Print=print,Path=path,Summary=result,Info="源编号    "+pkg.Source+"\r\n类型    "+pkg.Kind+
            "\r\n"+Summary(pkg)+"\r\n\r\n检查结果    "+explanation+"\r\n\r\n来源    "+path};
    }
    async void LoadPaths(string[] add){
        if(!Enabled)return;
        Enabled=false;
        try{
            installed.Rows.Clear();grid.Rows.Clear();details.Text="正在核对本地皮肤…";
            activeTitle.Text="已安装";pendingTitle.Text="待安装";
            if(root==null){location.Text="请选择基米包目录";details.Text=location.Text;return;}
            var plan=new Plan(root);
            location.Text=plan.Version+"     /     "+root;
            var known=plan.Installed().Select(r=>new Item{Record=r,Active=true}).Concat(plan.Disabled().Select(r=>new Item{Record=r})).OrderBy(k=>k.Record.Num("slot")).ToArray();
            foreach(var k in known){
                var r=k.Record;
                k.Name=r.Str("name");k.Print=r.Str("print");k.Summary=k.Active?"已启用":"已停用";
                k.Info="状态    "+k.Summary+"\r\n模型编号    "+r.Num("model")+"     槽位    "+r.Num("slot")+
                    "\r\n源编号    "+r.Num("source")+"\r\n类型    自制皮肤    ·    "+r.GetProperty("files").GetArrayLength()+" 个登记文件";
                var line=installed.Rows[installed.Rows.Add(k.Active,k.Name,k.Summary)];
                line.Tag=k;line.Cells["state"].Style.ForeColor=k.Active?accent:Color.LightSteelBlue;
            }
            installed.ClearSelection();
            activeTitle.Text="已安装   "+known.Length;
            string lib=Path.GetFullPath(Path.Combine(root,"../../../../自制皮肤"));
            add=add.Select(n=>Path.GetFullPath(n).TrimEnd('\\')).ToArray();
            string selected=add.Length==1?add[0]:null;
            if(Directory.Exists(lib))add=add.Where(path=>!path.Equals(lib,StringComparison.OrdinalIgnoreCase)).Concat(Sources(lib)).ToArray();
            paths=paths.Concat(add).Distinct(StringComparer.OrdinalIgnoreCase).Where(p=>File.Exists(p)||Directory.Exists(p)).ToList();
            foreach(string path in paths){
                Item item;
                details.Text="正在检查    "+Path.GetFileName(path);
                try{item=await Task.Run(()=>Inspect(path,known));}
                catch(Exception e){item=new Item{Name=Path.GetFileName(path),Summary="待检查",Path=path,Info=e.Message+"\r\n"+path};}
                var match=known.FirstOrDefault(k=>k.Print==item.Print);
                if(match!=null){match.Info+="\r\n\r\n"+item.Info;match.Path=path;continue;}
                grid.Rows[grid.Rows.Add(item.Name,item.Summary)].Tag=item;
            }
            grid.ClearSelection();
            pendingTitle.Text="待安装   "+grid.Rows.Count;
            details.Text="已启用 "+known.Count(k=>k.Active)+" 套     ·     已停用 "+known.Count(k=>!k.Active)+" 套";
            if(selected!=null)foreach(var table in new[]{installed,grid})foreach(DataGridViewRow r in table.Rows)
                if(string.Equals(((Item)r.Tag).Path,selected,StringComparison.OrdinalIgnoreCase)){
                    table.CurrentCell=r.Cells["name"];r.Selected=true;break;
                }
        }catch(Exception e){details.Text=e.Message;}
        finally{Enabled=true;}
    }
    async void InstallSelected(){
        bool refresh=false;
        try{
            IO.Require(grid.SelectedRows.Count==1,"请选择一套本地皮肤");
            string path=((Item)grid.SelectedRows[0].Tag).Path;
            IO.Require(path!=null,"请选择下方的本地来源行");
            Enabled=false;
            details.Text="正在调用基米包导入组件，预览模型和骨架…";
            var plan=new Plan(root);
            string result=await Task.Run(()=>NativeImport.Prepare(plan,Package.Inspect(path)));
            if(!plan.Changes.Any()){details.Text=result+"，无需重复安装。";return;}
            string preview=Path.GetFileName(path)+"  /  "+result+"\r\n\r\n"+string.Join("\r\n",plan.Changes);
            if(MessageBox.Show(preview,"确认备份并安装",MessageBoxButtons.OKCancel,MessageBoxIcon.Question)!=DialogResult.OK){
                details.Text="已取消，未写入。";return;
            }
            details.Text="正在备份并安装…";
            await Task.Run(()=>plan.Commit());
            refresh=true;
            MessageBox.Show(result+"\r\n已完成登记。启动基米包后，在游戏内的自制皮肤中选择。");
        }catch(Exception e){details.Text="安装停止，"+e.Message;}
        finally{Enabled=true;if(refresh)LoadPaths(new string[0]);}
    }
    void ProcessPlan(bool undo){
        var plan=new Plan(root);
        if(undo)plan.RestoreLast();
        else foreach(string path in installed.Rows.Cast<DataGridViewRow>().Select(r=>(Item)r.Tag).Where(k=>k.Active&&k.Path!=null).Select(k=>k.Path)){
            var pkg=Package.Inspect(path);
            if(pkg.Profile!=null)Adapter.Prepare(plan,pkg);
        }
        if(!plan.Changes.Any()){details.Text="没有待修复项。待导入的皮肤须先在原启动器登记。";return;}
        var preview=string.Join("\r\n",plan.Changes);
        if(MessageBox.Show("已退出游戏和启动器？将备份并处理以下文件。\r\n灰姑娘属实验性绑定，请核对登记。\r\n\r\n"+preview,
            undo?"还原上次写入":"确认批量适配",MessageBoxButtons.OKCancel,MessageBoxIcon.Warning,MessageBoxDefaultButton.Button2)==DialogResult.OK){
            string dir=plan.Commit();MessageBox.Show("已完成，备份保存在 "+dir);LoadPaths(new string[0]);
        }
    }
    void Report(){
        using(var f=new SaveFileDialog{FileName="skin-report.txt",Filter="TXT|*.txt"})
            if(f.ShowDialog()==DialogResult.OK)File.WriteAllLines(f.FileName,new[]{installed,grid}.SelectMany(t=>t.Rows.Cast<DataGridViewRow>()).Select(r=>(Item)r.Tag).Select(k=>k.Name+"    "+k.Summary));
    }
}
}
