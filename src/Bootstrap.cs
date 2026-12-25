using System;
using System.Diagnostics;
using System.IO;
using System.Linq;
using System.Windows.Forms;
class Bootstrap {
    [STAThread] static int Main(string[] args){
        try {
            var host=Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.ProgramFiles),"dotnet","dotnet.exe");
            var dll=Path.Combine(AppDomain.CurrentDomain.BaseDirectory,"SkinAdapter.dll");
            string arguments="\""+dll+"\" "+string.Join(" ",args.Select(x=>"\""+x.TrimEnd('\\').Replace("\"","")+"\""));
            using(var app=Process.Start(new ProcessStartInfo(host,arguments){UseShellExecute=false,CreateNoWindow=true})){
                app.WaitForExit();
                if(app.ExitCode!=0)MessageBox.Show("启动失败，请检查 .NET 8 Desktop Runtime x64 和程序文件。");
                return app.ExitCode;
            }
        }catch(Exception e){MessageBox.Show(e.Message);return 1;}
    }
}
