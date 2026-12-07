namespace EfbSetup;
public sealed class SetupForm:Form {
    readonly DarkCombo community=new(){Name="community",Dock=DockStyle.Fill,DropDownStyle=ComboBoxStyle.DropDown};
    readonly TextBox sim=new(){Name="simConfig",Dock=DockStyle.Fill};
    readonly TextBox airlabs=new(){Name="airlabsKey",Dock=DockStyle.Fill,PlaceholderText=Ui.T("可选；用于 Dispatch 随机真实航班")};
    readonly NumericUpDown port=new(){Name="port",Minimum=1024,Maximum=65535,Value=8385,Width=105};
    readonly Font englishFont=new("Segoe UI",18F,FontStyle.Regular,GraphicsUnit.Pixel);
    readonly Font chineseFont=new("Microsoft YaHei UI",18F,FontStyle.Regular,GraphicsUnit.Pixel);
    readonly Font headingFont=new("Segoe UI",32,FontStyle.Bold,GraphicsUnit.Pixel);
    readonly Font logFont=new("Consolas",17f,FontStyle.Regular,GraphicsUnit.Pixel);
    readonly Icon? appIcon=Environment.ProcessPath is string exe?Icon.ExtractAssociatedIcon(exe):null;
    readonly LogBox output=new(){Name="log",Multiline=true,ReadOnly=true,ScrollBars=ScrollBars.None,Dock=DockStyle.Fill,
        BackColor=Theme.Surface,ForeColor=Theme.Text,BorderStyle=BorderStyle.None};
    readonly FlatButton install=new(){Text=Ui.T("安装 / 更新"),Primary=true};
    readonly FlatButton uninstall=new(){Text=Ui.T("卸载")};
    readonly ProgressBar progress=new(){Dock=DockStyle.Fill,Visible=false,Margin=Padding.Empty};
    readonly Label status=new(){Text=Ui.T("就绪"),Dock=DockStyle.Fill,TextAlign=ContentAlignment.MiddleLeft,ForeColor=Theme.Muted};
    readonly FlatButton applyPort=new(){Name="applyPort",Text=Ui.T("应用端口")};
    readonly FlatButton logTab=new(){Text=Ui.T("日志"),Tab=true,Margin=new Padding(0,0,3,0)};
    readonly FlatButton airportTab=new(){Text=Ui.T("已安装机场"),Tab=true,Margin=new Padding(3,0,0,0)};
    readonly DarkCombo language=new(){Name="language",DropDownStyle=ComboBoxStyle.DropDownList,Width=180,Anchor=AnchorStyles.Right};
    readonly AirportListView airportView=new();
    readonly NavigraphView navigraphView;
    bool airportsLoaded,shown,settingLanguage;
    readonly List<string> logEntries=[];
    readonly Installer engine;
    readonly bool hasPayload,preview;
    readonly TableLayoutPanel[] inputs;
    List<InstallationLocation> detected=[];
    bool busy;
    string? logPath;
    public SetupForm(bool preview=false) {
        this.preview=preview;
        if(appIcon!=null)Icon=appIcon;
        Text=Ui.T("lEFB · 安装与管理");Font=Ui.Language=="zh"?chineseFont:englishFont;AutoScaleMode=AutoScaleMode.Dpi;
        var screen=Screen.FromPoint(Cursor.Position).WorkingArea;
        ClientSize=new Size(Math.Min(1080,screen.Width-36),Math.Clamp(screen.Height-112,600,914));
        MinimumSize=new Size(Math.Min(940,screen.Width),Math.Min(834,screen.Height-12));
        // Keep the airport grid usable even when the work area is shorter than the form.
        AutoScroll=true;AutoScrollMinSize=new Size(0,774);
        StartPosition=FormStartPosition.CenterScreen;
        BackColor=Theme.Canvas;ForeColor=Theme.Text;
        engine=new Installer(AppContext.BaseDirectory,Paths.DefaultRoot,true,Environment.ProcessPath);
        navigraphView=new NavigraphView(engine,preview);
        hasPayload=File.Exists(Path.Combine(AppContext.BaseDirectory,"package","zzz-lEFB","manifest.json"));
        var layout=Table(1,6);layout.Padding=new Padding(22,12,22,14);
        foreach(var h in new[]{64,164,72,144,0,56})layout.RowStyles.Add(new RowStyle(h==0?SizeType.Percent:SizeType.Absolute,h==0?100:h));
        var header=Table(4,1);header.Padding=new Padding(0,0,0,10);
        Columns(header,54,0,122,184);
        header.Controls.Add(new FlightMark(),0,0);
        header.Controls.Add(new Label{Text="lEFB",Font=headingFont,Dock=DockStyle.Fill,TextAlign=ContentAlignment.MiddleLeft,Margin=Padding.Empty},1,0);
        var languageLabel=LabelFor(Ui.T("语言"));languageLabel.TextAlign=ContentAlignment.MiddleRight;languageLabel.Margin=new Padding(0,0,12,0);languageLabel.ForeColor=Theme.Muted;
        header.Controls.Add(languageLabel,2,0);
        language.Items.AddRange(["System / 系统","English","简体中文"]);language.SelectedIndex=Ui.Mode=="en"?1:Ui.Mode=="zh"?2:0;
        language.Anchor=AnchorStyles.Top|AnchorStyles.Left;
        header.Controls.Add(new FieldBox(language){Margin=new Padding(0,7,0,7)},3,0);
        layout.Controls.Add(header,0,0);

        var folders=Section(3,3,180,0,128);
        AddRow(folders,"Community",community,0,BrowseCommunity);
        AddRow(folders,Ui.T("MSFS 配置目录"),sim,1,BrowseSim);
        var detectButton=new FlatButton{Text=Ui.T("重新检测")};
        detectButton.Click+=(_,_)=>Detect();folders.Controls.Add(detectButton,2,2);
        var hint=LabelFor(Ui.T("配置目录内含 UserCfg.opt，用于注册模拟器自动启动。"));
        hint.ForeColor=Theme.Muted;folders.Controls.Add(hint,1,2);
        layout.Controls.Add(folders.Parent!,0,1);

        var network=Section(3,1,180,0,128);
        network.Controls.Add(LabelFor(Ui.T("LAN 端口")),0,0);
        network.Controls.Add(new FieldBox(port),1,0);network.Controls.Add(applyPort,2,0);
        layout.Controls.Add(network.Parent!,0,2);

        var services=Section(2,2,180,0);
        services.RowStyles[0].SizeType=SizeType.Absolute;services.RowStyles[0].Height=46;
        services.Controls.Add(LabelFor("AirLabs API key"),0,0);services.Controls.Add(new FieldBox(airlabs),1,0);
        var navLabel=LabelFor("Navigraph");navLabel.TextAlign=ContentAlignment.TopLeft;navLabel.Padding=new Padding(0,12,0,0);
        services.Controls.Add(navLabel,0,1);services.Controls.Add(navigraphView,1,1);
        layout.Controls.Add(services.Parent!,0,3);
        inputs=[folders,network,services];

        var activity=new Card{Margin=Padding.Empty,Padding=new Padding(9,8,9,9)};
        var pane=Table(1,2);pane.RowStyles.Add(new RowStyle(SizeType.Absolute,44));pane.RowStyles.Add(new RowStyle(SizeType.Percent,100));
        var tabs=Table(2,1);tabs.Name="activityTabs";
        tabs.ColumnStyles.Add(new ColumnStyle(SizeType.Percent,50));tabs.ColumnStyles.Add(new ColumnStyle(SizeType.Percent,50));
        tabs.Controls.Add(logTab,0,0);tabs.Controls.Add(airportTab,1,0);
        pane.Controls.Add(tabs,0,0);
        var content=new Panel{Dock=DockStyle.Fill,Margin=new Padding(0,6,0,0),Padding=new Padding(8,6,8,4)};
        output.Font=logFont;
        content.Controls.Add(output);content.Controls.Add(airportView);pane.Controls.Add(content,0,1);
        activity.Controls.Add(pane);layout.Controls.Add(activity,0,4);
        logTab.Click+=(_,_)=>SelectView(false);airportTab.Click+=(_,_)=>SelectView(true);SelectView(false);
        var footer=Table(3,1);footer.Padding=new Padding(0,9,0,0);Columns(footer,0,144,186);
        var current=Table(1,2);current.RowStyles.Add(new RowStyle(SizeType.Percent,100));current.RowStyles.Add(new RowStyle(SizeType.Absolute,4));
        current.Controls.Add(status,0,0);current.Controls.Add(progress,0,1);
        footer.Controls.Add(current,0,0);footer.Controls.Add(uninstall,1,0);footer.Controls.Add(install,2,0);
        layout.Controls.Add(footer,0,5);Controls.Add(layout);
        Ui.Apply(this);
        language.SelectedIndexChanged+=(_,_)=>{
            if(settingLanguage||busy)return;
            var mode=language.SelectedIndex==1?"en":language.SelectedIndex==2?"zh":"auto";
            try{Ui.Set(mode,preview?null:Paths.DefaultRoot);ApplyLanguage();}
            catch(Exception error){ApplyLanguage();Log(Ui.T("语言设置未保存：")+error.Message);}
        };
        community.SelectedIndexChanged+=async(_,_)=>{var entry=detected.FirstOrDefault(x=>x.Community==community.Text);if(entry!=null)sim.Text=entry.Config;if(shown)await InitializeAirports();};
        community.Validated+=async(_,_)=>{if(shown)await InitializeAirports();};
        install.Click+=async(_,_)=>{var options=new InstallOptions(community.Text,sim.Text,Lan:true,Port:(int)port.Value,AutoStart:true,StartNow:false,AirlabsApiKey:airlabs.Text);await Work(()=>{LogThread(engine.Install(options,new ProgressRelay(LogThread)));LogThread(Ui.T("LAN 服务将在下次启动 MSFS 2024 时自动运行。"));});airportsLoaded=false;await InitializeAirports();};
        uninstall.Click+=async(_,_)=>{if(MessageBox.Show(this,Ui.T("将移除 zzz-lEFB 和 LAN 服务及其自动启动项，不恢复旧版本。是否继续？"),Ui.T("卸载 lEFB"),MessageBoxButtons.YesNo,MessageBoxIcon.Question)==DialogResult.Yes)await Work(()=>engine.Uninstall(new ProgressRelay(LogThread)));};
        airportView.RefreshRequested+=async(_,_)=>{
            var communityPath=community.Text;var configPath=sim.Text;AirportInventory? refreshed=null;
            await Work(()=>{refreshed=engine.RefreshAirports(communityPath,configPath);LogThread(Ui.F("机场列表已刷新：已选 {0} / {1} 个机场。",refreshed.Icaos.Length,refreshed.Airports.Length));foreach(var warning in refreshed.Warnings)LogThread(Ui.T("机场扫描提示：")+warning);});
            if(refreshed!=null){airportView.ShowInventory(refreshed);airportsLoaded=true;}
        };
        airportView.SelectionChanged+=(icao,enabled)=>{
            if(preview)return;
            engine.SetAirportEnabled(icao,enabled);
        };
        airportView.SelectionFailed+=e=>{Log(Ui.T("机场选择未保存：")+e.Message);status.Text=Ui.T("机场选择未保存");MessageBox.Show(this,e.Message,Ui.T("机场选择未保存"),MessageBoxButtons.OK,MessageBoxIcon.Error);};
        applyPort.Click+=async(_,_)=>{var value=(int)port.Value;await Work(()=>{engine.ApplyPort(value);LogThread(Ui.T("端口配置已更新，下次进入飞机时生效。\r\n")+engine.ConnectionDetails());});};
        FormClosing+=(_,e)=>{if(busy)e.Cancel=true;};
        if(preview){community.Text=@"A:\Games\MSFS2024\Community";sim.Text=@"C:\Users\Pilot\AppData\Local\Packages\Microsoft.Limitless_8wekyb3d8bbwe\LocalCache";airlabs.Text="example-airlabs-key";Log(Ui.T("已载入现有安装。"));Log(Ui.T("在局域网内的其他设备上访问 EFB：")+"http://192.168.1.20:8385/");Log(Ui.T("本机：")+"http://127.0.0.1:8385/");Log(Ui.T("LAN 服务随 MSFS 2024 自动启动。"));}
        else {Detect();Safe(()=>{engine.CleanupStorage(new ProgressRelay(Log));airlabs.Text=engine.Airlabs().ApiKey;var state=engine.State();if(state!=null){community.Text=state.CommunityPath;sim.Text=state.SimConfigPath;var cfg=engine.Config();if(cfg!=null&&cfg.Port is >=1024 and <=65535)port.Value=cfg.Port;Log(Ui.T("已载入现有安装。"));if(state.WithLan){Log(engine.ConnectionDetails());Log(state.AutoStart?Ui.T("LAN 服务随 MSFS 2024 自动启动。"):Ui.T("安装 / 更新后将启用随 MSFS 2024 自动启动。"));}}if(!hasPayload)Log(Ui.T("此窗口可配置和卸载。安装或更新请从解压后的完整安装包运行。"));});}
        Availability();
        // Start on a neutral control so the detected path cannot be overwritten by typing.
        ActiveControl=logTab;
        Shown+=async(_,_)=>{community.Select(0,0);shown=true;await InitializeAirports();};
    }
    internal void ApplyLanguage(){
        SuspendLayout();try{
            Ui.Apply(this);Font=Ui.Language=="zh"?chineseFont:englishFont;
            airlabs.PlaceholderText=Ui.T("可选；用于 Dispatch 随机真实航班");
            language.AccessibleName=Ui.T("语言");settingLanguage=true;
            try{language.SelectedIndex=Ui.Mode=="en"?1:Ui.Mode=="zh"?2:0;}finally{settingLanguage=false;}
            airportView.ApplyLanguage();navigraphView.ApplyLanguage();output.Text=string.Join(Environment.NewLine,logEntries.Select(Ui.Render))+Environment.NewLine;
        }finally{ResumeLayout(true);}
    }
    async Task InitializeAirports(){
        if(airportsLoaded||busy)return;
        if(preview){airportView.ShowInventory(PreviewAirports());airportsLoaded=true;return;}
        // A first-time user may still need to choose Community manually. Retry
        // after path selection; never replace a missing path with an empty scan.
        if(!engine.HasLocalAirports&&!Directory.Exists(community.Text))return;
        var communityPath=community.Text;var simPath=sim.Text;AirportInventory? loaded=null;
        await Work(()=>loaded=engine.LoadOrScanAirports(communityPath,simPath),quiet:true);
        if(loaded!=null){airportView.ShowInventory(loaded);airportsLoaded=true;}
    }
    internal void PreviewAirportTab(){SelectView(true);}
    internal void PreviewNavigraphTab(){SelectView(false);navigraphView.Focus();}
    static AirportInventory PreviewAirports()=>AirportInventoryStore.Normalize(new AirportInventory{Airports=[
        new("EDDF",[],"Frankfurt Airport",false,Creator:"Example Studio A"),new("EGLL",[],"London Heathrow Airport",Creator:"Example Studio B"),new("OMDB",[],"Dubai International Airport",Creator:"Example Studio C"),
        new("VHHH",[],"Hong Kong International Airport",Creator:"Example Studio A"),new("YBBN",[],"Brisbane Airport"),new("YMML",[],"Melbourne Airport",Creator:"Example Studio B")]});
    static TableLayoutPanel Table(int cols,int rows){
        var t=new TableLayoutPanel{ColumnCount=cols,RowCount=rows,Dock=DockStyle.Fill,Margin=Padding.Empty};
        if(rows==1)t.RowStyles.Add(new RowStyle(SizeType.Percent,100));
        if(cols==1)t.ColumnStyles.Add(new ColumnStyle(SizeType.Percent,100));
        return t;
    }
    static void Columns(TableLayoutPanel table,params int[] sizes){
        foreach(int width in sizes)table.ColumnStyles.Add(new ColumnStyle(width==0?SizeType.Percent:SizeType.Absolute,width==0?100:width));
    }
    static TableLayoutPanel Section(int cols,int rows,params int[] widths){
        var card=new Card();var table=Table(cols,rows);Columns(table,widths);
        if(rows>1)for(int i=0;i<rows;i++)table.RowStyles.Add(new RowStyle(SizeType.Percent,100f/rows));
        card.Controls.Add(table);return table;
    }
    static Label LabelFor(string text)=>new(){Text=text,Dock=DockStyle.Fill,TextAlign=ContentAlignment.MiddleLeft,Margin=Padding.Empty};
    void AddRow(TableLayoutPanel inputs,string label,Control control,int row,Action browse){
        inputs.Controls.Add(LabelFor(label),0,row);inputs.Controls.Add(new FieldBox(control),1,row);
        var button=new FlatButton{Text=Ui.T("浏览…")};button.Click+=(_,_)=>Safe(browse);inputs.Controls.Add(button,2,row);
    }
    void SelectView(bool airports){
        logTab.Selected=!airports;airportTab.Selected=airports;
        output.Visible=!airports;airportView.Visible=airports;
        if(airports&&shown)_=InitializeAirports();
    }
    void BrowseCommunity(){using var dialog=new FolderBrowserDialog{Description=Ui.T("选择 MSFS 2024 的 Community 或 Community2024 文件夹"),UseDescriptionForTitle=true};if(Directory.Exists(community.Text))dialog.SelectedPath=community.Text;if(dialog.ShowDialog(this)==DialogResult.OK){community.Text=dialog.SelectedPath;if(shown)_=InitializeAirports();}}
    void BrowseSim(){using var dialog=new FolderBrowserDialog{Description=Ui.T("选择包含 UserCfg.opt 的 MSFS 2024 配置目录"),UseDescriptionForTitle=true};if(Directory.Exists(sim.Text))dialog.SelectedPath=sim.Text;if(dialog.ShowDialog(this)==DialogResult.OK)sim.Text=dialog.SelectedPath;}
    void Detect(){Safe(()=>{var result=Paths.Detect();detected=result.Locations;community.Items.Clear();foreach(var c in detected.Select(x=>x.Community).Where(x=>x.Length>0).Distinct())community.Items.Add(c);if(community.Items.Count>0){community.SelectedIndex=0;Log(Ui.T("已检测到 Community。若有多个目录，请从下拉列表选择。"));}else Log(Ui.T("未自动找到 Community，请点击“浏览”手动选择。"));if(detected.Count>0&&string.IsNullOrWhiteSpace(sim.Text))sim.Text=detected[0].Config;foreach(var warning in result.Warnings)Log(warning);});}
    void EnsureLog(){if(logPath!=null)return;var folder=Path.Combine(Paths.DefaultRoot,"logs");Directory.CreateDirectory(folder);logPath=Path.Combine(folder,"setup-"+DateTime.Now.ToString("yyyyMMdd-HHmmss")+".log");File.WriteAllText(logPath,"");}
    void Log(string text){if(InvokeRequired){LogThread(text);return;}logEntries.Add(text);var translated=Ui.Render(text);output.AppendText(translated+Environment.NewLine);if(!preview){try{EnsureLog();File.AppendAllText(logPath!,DateTimeOffset.Now.ToString("o")+" "+translated+Environment.NewLine);}catch{}}}
    void LogThread(string text){if(!IsDisposed)BeginInvoke(new Action(()=>Log(text)));}
    void Safe(Action action){try{action();}catch(Exception e){Log(Ui.T("错误：")+e.Message);}}
    void Availability(){InstallState? state=null;try{if(!preview)state=engine.State();}catch{}foreach(var panel in inputs)panel.Enabled=!busy;progress.Visible=busy;language.Enabled=!busy;applyPort.Enabled=!busy&&state?.WithLan==true;airportView.SetBusy(busy);navigraphView.SetBusy(busy);install.Enabled=!busy&&(hasPayload||preview);uninstall.Enabled=!busy&&state!=null;}
    async Task Work(Action action,bool quiet=false){if(busy)return;busy=true;Availability();progress.Style=ProgressBarStyle.Marquee;if(!quiet)status.Text=Ui.T("正在处理，请勿关闭窗口…");try{await Task.Run(action);if(!quiet)status.Text=Ui.T("操作完成");}catch(Exception e){status.Text=Ui.T("未完成，请查看下方原因");Log(Ui.T("失败：")+e);MessageBox.Show(this,e.Message+Ui.T("\r\n\r\n完整信息已保存在日志中。"),Ui.T("操作未完成"),MessageBoxButtons.OK,MessageBoxIcon.Error);}finally{busy=false;progress.Style=ProgressBarStyle.Blocks;Availability();}}
    [System.Runtime.InteropServices.DllImport("dwmapi.dll")]
    static extern int DwmSetWindowAttribute(IntPtr hwnd,int attribute,ref int value,int size);
    protected override void OnHandleCreated(EventArgs e){
        base.OnHandleCreated(e);
        if(!OperatingSystem.IsWindowsVersionAtLeast(10,0,22000)||SystemInformation.HighContrast)return;
        const int DWMWA_CAPTION_COLOR=35;
        int color=ColorTranslator.ToWin32(Theme.Canvas);
        DwmSetWindowAttribute(Handle,DWMWA_CAPTION_COLOR,ref color,sizeof(int));
    }
    protected override void Dispose(bool disposing){
        base.Dispose(disposing);
        if(disposing){englishFont.Dispose();chineseFont.Dispose();headingFont.Dispose();logFont.Dispose();appIcon?.Dispose();}
    }
    sealed class ProgressRelay(Action<string> report):IProgress<string>{public void Report(string value)=>report(value);}
}
