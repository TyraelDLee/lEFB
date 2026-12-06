namespace EfbSetup;
internal static class Program {
    [STAThread] static int Main(string[] args) {
        ApplicationConfiguration.Initialize();
#if DEBUG
        // Test/preview modes must not read or change the user's language file.
        if(args.Any(a=>a.StartsWith("--preview",StringComparison.Ordinal))||args.Contains("--self-test")||args.Contains("--package-test"))Ui.Set(args.Any(a=>a.EndsWith("-zh",StringComparison.Ordinal))?"zh":"en");
        else Ui.Initialize(Paths.DefaultRoot);
        if(args.Length==2&&args[0]=="--self-test")return SelfTest.Run(args[1]);
        if(args.Length==3&&args[0]=="--package-test")return SelfTest.Package(args[1],args[2]);
        if(args.Length==2&&(args[0]=="--preview"||args[0]=="--preview-airports"||args[0]=="--preview-zh"||args[0]=="--preview-airports-zh"||args[0]=="--preview-navigraph"||args[0]=="--preview-navigraph-zh")) {
            using var form=new SetupForm(preview:true);form.ShowInTaskbar=false;form.Opacity=0;form.Show();Application.DoEvents();form.PerformLayout();
            if(args[0].Contains("airports",StringComparison.Ordinal)){form.PreviewAirportTab();Application.DoEvents();form.PerformLayout();}
            if(args[0].Contains("navigraph",StringComparison.Ordinal)){form.PreviewNavigraphTab();Application.DoEvents();form.PerformLayout();}
            using var bmp=new Bitmap(form.Width,form.Height);form.DrawToBitmap(bmp,new Rectangle(Point.Empty,form.Size));bmp.Save(args[1]);return 0;
        }
#else
        if (args.Length != 0 && !(args.Length == 1 && args[0] == "--manage")) return 2;
        Ui.Initialize(Paths.DefaultRoot);
#endif
        using var mutex=new Mutex(true,"Local\\lEFBSetup",out var owned);
        if(!owned){MessageBox.Show(Ui.T("安装器已经打开，请切换到现有窗口。"),"lEFB");return 0;}
        Application.ThreadException+=(_,e)=>MessageBox.Show(e.Exception.Message,Ui.T("lEFB 安装器"),MessageBoxButtons.OK,MessageBoxIcon.Error);
        Application.Run(new SetupForm());return 0;
    }
}
