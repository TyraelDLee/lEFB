using System.Net;
using System.Net.Sockets;
using System.Text.Json;
using System.Xml.Linq;

namespace EfbSetup;
internal static class SelfTest {
    static void Check(bool value,string reason){if(!value)throw new Exception(reason);}
    static void Put(string file,string text){Directory.CreateDirectory(Path.GetDirectoryName(file)!);File.WriteAllText(file,text);}
    static int FreePort(){var l=new TcpListener(IPAddress.Loopback,0);l.Start();var port=((IPEndPoint)l.LocalEndpoint).Port;l.Stop();return port;}
    static void ScanAirports(string root) {
        var packages=Path.Combine(root,"Scanner");var community=Path.Combine(packages,"Community2024");var config=Path.Combine(root,"ScannerConfig");Directory.CreateDirectory(community);
        Put(Path.Combine(config,"UserCfg.opt"),$"InstalledPackagesPath \"{packages}\"");
        Put(Path.Combine(community,"maker-airport-vhhh-hongkong","manifest.json"),"{\"content_type\":\"SCENERY\",\"title\":\"VHHH Hong Kong Airport\"}");
        Put(Path.Combine(community,"maker-airport-vhhh-hongkong","layout.json"),"{\"content\":[{\"path\":\"AirportServices/VHHH/Services.spb\"}]}");
        Put(Path.Combine(packages,"Community","maker-yaye-ayersrock","manifest.json"),"{\"content_type\":\"SCENERY\",\"title\":\"YAYE Ayers Rock Airport\",\"package_order_hint\":\"CUSTOM_SCENERY\"}");
        Put(Path.Combine(packages,"Official2024","OneStore","maker-airport-ymml-melbourne","manifest.json"),"{\"content_type\":\"SCENERY\",\"title\":\"YMML Melbourne Airport\",\"package_order_hint\":\"CUSTOM_AIRPORT\"}");
        Put(Path.Combine(packages,"StreamedPackages","fs20-maker-airport-ebbr-brussels","content","minimal.fsarchive"),"Do not decode or change");
        Put(Path.Combine(packages,"Official2020","Steam","maker-airport-vhhh-hongkong","manifest.json"),"{\"content_type\":\"SCENERY\"}");
        Put(Path.Combine(community,"global-services","manifest.json"),"{\"content_type\":\"SCENERY\",\"title\":\"Global Services\"}");
        Put(Path.Combine(community,"global-services","layout.json"),"{\"content\":[{\"path\":\"AirportServices/KLAX/Services.spb\"}]}");
        Put(Path.Combine(community,"aircraft-airport-kjfk","manifest.json"),"{\"content_type\":\"AIRCRAFT\"}");
        Put(Path.Combine(community,"maker-airport-lasvegas","manifest.json"),"{\"content_type\":\"SCENERY\",\"title\":\"Las Vegas Airport\"}");
        Put(Path.Combine(community,"bad-airport-egll-london","manifest.json"),"broken JSON");
        Put(Path.Combine(community,"maker-airport-city","manifest.json"),"{\"content_type\":\"SCENERY\",\"title\":\"CITY Airport scenery\"}");
        Put(Path.Combine(community,"maker-airport-vhhh-extra","manifest.json"),"{\"content_type\":\"SCENERY\",\"title\":\"BATC Airport compatibility\"}");
        // Patch-only airports must disappear; a patch for a separately installed
        // real airport must not remove that airport or count as its provenance.
        Put(Path.Combine(community,"fix-airport-klax-patch","manifest.json"),"{\"content_type\":\"SCENERY\",\"title\":\"KLAX Airport Fix\",\"package_order_hint\":\"CUSTOM_AIRPORT_PATCH\"}");
        Put(Path.Combine(community,"fix-airport-klax-patch","layout.json"),"{\"content\":[{\"path\":\"AirportServices/KLAX/Services.spb\"}]}");
        Put(Path.Combine(community,"fix-airport-vhhh-patch","manifest.json"),"{\"content_type\":\"SCENERY\",\"title\":\"VHHH Airport Fix\",\"package_order_hint\":\"CUSTOM_AIRPORT_PATCH\"}");
        Put(Path.Combine(community,"fix-airport-vhhh-patch","layout.json"),"not JSON - patch layout must not be read");
        Put(Path.Combine(packages,"Official2024","OneStore","fix-airport-wsss-patch","manifest.json"),"{\"content_type\":\"SCENERY\",\"title\":\"WSSS Airport Fix\",\"package_order_hint\":\" custom_airport_patch \"}");
        Put(Path.Combine(packages,"StreamedPackages","fix-airport-eham-patch","content","manifest.json"),"{\"content_type\":\"SCENERY\",\"title\":\"EHAM Airport Fix\",\"package_order_hint\":\"CUSTOM_AIRPORT_PATCH\"}");
        Put(Path.Combine(community,"fix-airport-unknown","manifest.json"),"{\"content_type\":\"SCENERY\",\"title\":\"Airport Fix\",\"package_order_hint\":\"CUSTOM_AIRPORT_PATCH\"}");
        var before=Directory.GetFiles(packages,"*",SearchOption.AllDirectories).ToDictionary(p=>p,File.ReadAllText);
        var inventory=AirportScanner.Scan(community,config);
        Check(inventory.Icaos.SequenceEqual(new[]{"EBBR","EGLL","VHHH","YAYE","YMML"}),"Scanner extracts sorted distinct Community, Official and streamed ICAOs, ignoring service/aircraft packs");
        Check(inventory.Airports.Single(a=>a.Icao=="VHHH").Packages.Length==3&&!inventory.Icaos.Contains("BATC"),"Scanner retains provenance and prefers airport codes over unrelated title words");
        Check(!inventory.Icaos.Intersect(new[]{"KLAX","WSSS","EHAM"}).Any()&&inventory.Airports.All(a=>a.Packages.All(p=>!p.Package.StartsWith("fix-"))),"Explicit patches excluded in Community, Official and streamed packages; real VHHH preserved");
        Check(inventory.UnresolvedPackages.All(p=>!p.Package.StartsWith("fix-")),"Patches are excluded, not listed as unresolved airports");
        Check(inventory.Icaos.Contains("YAYE")&&inventory.Icaos.Contains("YMML")&&inventory.Icaos.Contains("VHHH"),"Missing or non-CUSTOM_AIRPORT hint does not reject airports");
        Check(inventory.UnresolvedPackages.Length==2&&inventory.Warnings.Length==1,"Scanner records unknown packages and bad metadata without failing");
        Check(!inventory.AvailabilityVerified&&inventory.ScannedAtUtc!=null,"Scanner does not claim package enablement");
        var json=JsonSerializer.Serialize(inventory);Check(!json.Contains(packages.Replace("\\","\\\\")),"Shared inventory contains no absolute local paths");
        foreach(var file in before)Check(File.ReadAllText(file.Key)==file.Value,"Scanner must not change scenery packages");
        Check(AirportScanner.Scan(community,"").Icaos.SequenceEqual(inventory.Icaos),"Scanner supports EFB-only install without UserCfg");
    }
    static void CheckImports(string package,bool lan) {
        var entries=Directory.GetFiles(package,"PMDGTablet*.html",SearchOption.AllDirectories);
        Check(entries.Length>0,"Tablet pages exist");
        foreach(var file in entries) {
            var text=File.ReadAllText(file);
            var config="/lan-bridge/lan-bridge-config.js";var host="/lan-bridge/lan-bridge-host.js";
            Check(text.Split(config).Length-1==(lan?1:0),"Config import count: "+file);
            Check(text.Split(host).Length-1==(lan?1:0),"Host import count: "+file);
            if(lan)Check(text.IndexOf(config,StringComparison.Ordinal)<text.IndexOf(host,StringComparison.Ordinal),"Config must load before host: "+file);
        }
    }
    public static int Run(string output) {
        output=Paths.Full(output);Directory.CreateDirectory(output);
        var root=Path.Combine(output,"gui-test-"+Guid.NewGuid().ToString("N"));Directory.CreateDirectory(root);
        var checks=new List<string>();var log=new List<string>();
        try {
            LanguageSelfTest.Run(root);checks.Add("Installer languages: system fallback, persisted override, bilingual messages and live switching without losing input or airport selections");
            MaintenanceSelfTest.Run(root);checks.Add("旧管理器/缓存/旧备份清理，登录与安全数据保留，占用文件跳过及重试");
            ScanAirports(root);checks.Add("机场元数据扫描：Community/Community2024、Official2020/2024、流式缓存、去重来源、无配置路径、损坏文件与未识别包；不修改机场文件，不确认启用状态");
            checks.Add("排除 CUSTOM_AIRPORT_PATCH：覆盖 Community / Official / 流式 content、大小写和空格、补丁专有机场及真实机场加补丁；缺失或其他 hint 仍沿用原识别规则");
            AirportInventorySelfTest.Run(root);checks.Add("机场管理：旧列表迁移、默认勾选、机场名称、即时保存、仅启用 ICAO、增量 layout、刷新保留排除项、新机场和重现机场、空列表、损坏文件保护及复选框失败回退");
            checks.Add("机场制作组：manufacturer 优先、creator 回退、空白/缺失/null/非字符串处理、旧列表兼容、同 ICAO 多制作组去重、持久化与刷新保留选择、制作组排序后正确勾选");
            checks.Add("机场启动加载：已有列表保留勾选且不扫描或写入；无列表首次扫描生成；手动刷新才发现新机场；损坏列表不被重扫覆盖");
            var local=Path.Combine(root,"本地资料");var roaming=Path.Combine(root,"用户资料");
            var cfgRoot=Path.Combine(local,"Packages","Microsoft.Limitless_8wekyb3d8bbwe","LocalCache");
            Check(Paths.Detect(local,roaming).Locations.Count==0,"Empty discovery");
            var packages=Path.Combine(root,"游戏目录");var community=Path.Combine(packages,"Community");Directory.CreateDirectory(community);
            Put(Path.Combine(cfgRoot,"UserCfg.opt"),$"InstalledPackagesPath \"{packages}\"");
            var locations=Paths.Detect(local,roaming).Locations;
            Check(locations.Count==1&&locations[0].Community==community,"Single path must not truncate");
            Directory.CreateDirectory(Path.Combine(packages,"Community2024"));
            Put(Path.Combine(roaming,"Microsoft Flight Simulator 2024","UserCfg.opt"),$"InstalledPackagesPath \"{packages}\"");
            Check(Paths.Detect(local,roaming).Locations.Count==4,"Both versions/folders found");
            checks.Add("自动检测：零个、单个、多个路径，Steam / Store，Community2024，中文路径");
            var bundle=Path.Combine(root,"Bundle");var source=Path.Combine(bundle,"package","zzz-lEFB");
            var htmlRelative="html_ui/Pages/VCockpit/Instruments/PMDGTablet/pmdg-777-300ER/PMDGTabletCA.html";
            Put(Path.Combine(source,"manifest.json"),"{\"creator\":\"lEFB\",\"title\":\"lEFB Tablet Extension\"}");
            var import="<script type=\"text/html\" import-script=\"/Pages/VCockpit/Instruments/PMDGTablet/lan-bridge/lan-bridge-host.js\"></script>\n";
            Put(Path.Combine(source,htmlRelative),import+"<div>EFB</div>");
            Put(Path.Combine(source,Installer.HostRelative,"lan-bridge-host.js"),"// fixture");
            Put(Path.Combine(source,Installer.HostRelative,"lan-bridge-config.js"),"// disabled");
            Put(Path.Combine(source,"html_ui","app.js"),"// existing GSX, BATC and landing analysis fixture");
            var app=Path.Combine(root,"UserApp");var target=Path.Combine(community,"zzz-lEFB");
            // A file here makes any attempt to create/use backups fail immediately.
            Put(Path.Combine(app,"backups"),"Do not touch legacy backup storage");
            Put(Path.Combine(community,"pmdg-aircraft-777","vendor.txt"),"Vendor package stays intact");
            Put(Path.Combine(community,"maker-airport-vhhh-hongkong","manifest.json"),"{\"content_type\":\"SCENERY\",\"title\":\"VHHH Hong Kong Airport\"}");
            Put(Path.Combine(target,"original.txt"),"original EFB");
            var engine=new Installer(bundle,app,false);var progress=new Log(log);
            bool protectedFolder=false;
            try{engine.Install(new(community,"",false,StartNow:false),progress);}catch(IOException){protectedFolder=true;}
            Check(protectedFolder&&File.ReadAllText(Path.Combine(target,"original.txt"))=="original EFB","Unrelated Community folder retained");
            File.Move(Path.Combine(target,"original.txt"),Path.Combine(root,"unrelated.txt"));
            engine.Install(new(community,"",false,StartNow:false,AirlabsApiKey:"SELF-TEST-ONLY-KEY"),progress);
            var hint=Path.Combine(target,Installer.SimBriefHint);
            Check(File.ReadAllText(hint).Trim()=="window.LEFB_SIMBRIEF_DETECTED = false;","Missing SimBrief must not block installation");
            var official=Path.Combine(packages,"Official2024","OneStore","renamed-simbrief");
            Put(Path.Combine(official,"manifest.json"),"{\"content_type\":\"MISC\"}");
            Put(Path.Combine(official,"html_ui/efb_ui/efb_apps/NavigraphSimBriefApp/NavigraphSimBriefApp.js"),"// fixture");
            Check(ThinTablet.DetectSimBrief(community)==false,"Partial SimBrief package lacks its login module");
            Put(Path.Combine(official,"modules/simbrief_efb_datastore.wasm"),"fixture");
            Check(engine.Airlabs().ApiKey=="SELF-TEST-ONLY-KEY","AirLabs key persisted in EFB-only mode");
            Check(File.ReadAllText(Path.Combine(target,Installer.AirlabsRelative)).Contains("SELF-TEST-ONLY-KEY"),"Native AirLabs settings installed");
            Check(File.ReadAllText(Path.Combine(target,Installer.AirportsRelative))==File.ReadAllText(Path.Combine(app,"installed-airports.json")),"Airport snapshot copied to native EFB and local app data");
            Check(engine.Airports().Icaos.SequenceEqual(new[]{"VHHH"}),"Installed airports initially enabled");
            engine.SetAirportEnabled("VHHH",false);var savedAt=File.GetLastWriteTimeUtc(Path.Combine(app,"installed-airports.json"));
            engine.SetAirportEnabled("VHHH",false);Check(File.GetLastWriteTimeUtc(Path.Combine(app,"installed-airports.json"))==savedAt,"Unchanged checkbox has no IO");
            Check(engine.RefreshAirports("ignored","").Icaos.Length==0,"Manager refresh uses installed paths and preserves selection");
            Check(engine.State()?.WithLan==false,"EFB-only state");
            Check(!Directory.Exists(Path.Combine(target,Installer.HostRelative)),"EFB-only host removed");
            Check(!File.ReadAllText(Path.Combine(target,htmlRelative)).Contains("lan-bridge"),"EFB-only imports removed");
            Check(!File.Exists(Path.Combine(app,"lEFB.exe")),"EFB-only has no service");
            Check(!File.Exists(Path.Combine(app,"bridge.json")),"EFB-only has no new service config");
            checks.Add("仅 EFB：无需 UserCfg、无需 LAN 安装包，不安装服务或桥接脚本");
            // Regression: a reused EFB-only payload has scripts on disk but no imports.
            Put(Path.Combine(source,htmlRelative),"<div>EFB</div>");
            Put(Path.Combine(source,htmlRelative.Replace("CA.html","FO.html")),"<div>EFB FO</div>");
            Put(Path.Combine(bundle,"service","lEFB.exe"),"Never execute this test stub");
            Put(Path.Combine(bundle,"service","navigraph","settings.json"),"Bundle runtime data must not install");
            Put(Path.Combine(app,"navigraph","browser-profile","preserve.txt"),"Existing isolated sign-in profile");
            Put(Path.Combine(bundle,"service","web","index.html"),"fixture");
            Put(Path.Combine(cfgRoot,"exe.xml"),"<SimBase.Document Type=\"Launch\" version=\"1,0\"><Launch.Addon><Name>Other Addon</Name><Path>C:\\Other.exe</Path></Launch.Addon></SimBase.Document>");
            var port=FreePort();var options=new InstallOptions(community,cfgRoot,true,port,true,false);
            var savedSession="{\"Enabled\":false,\"Remembered\":true,\"Browser\":\"chrome\"}";
            Put(Path.Combine(app,"navigraph","settings.json"),savedSession);
            engine.Install(options,progress);var originalHostKey=engine.Config()!.HostKey;
            Check(File.ReadAllText(hint).Trim()=="window.LEFB_SIMBRIEF_DETECTED = true;","Upgrade rechecks SimBrief in the official store");
            checks.Add("Dispatch installation hint: absent, incomplete and renamed official app, rechecked on upgrade");
            Check(File.ReadAllText(Path.Combine(app,"navigraph","settings.json"))==savedSession&&File.ReadAllText(Path.Combine(app,"navigraph","browser-profile","preserve.txt"))=="Existing isolated sign-in profile","Runtime browser state is not installed from the bundle; existing user profile is preserved");
            Check(engine.State()!.ServiceFiles.All(value=>!value.Replace('\\','/').StartsWith("navigraph/",StringComparison.OrdinalIgnoreCase)),"Browser runtime files must not become managed payload files");
            checks.Add("Navigraph upgrade: preserve exact saved settings, browser identity and installed login profile; exclude bundled runtime state");
            Check(engine.Airports().Icaos.Length==0&&!engine.Airports().Airports.Single().Enabled,"Update and EFB/LAN mode change preserve airport selection");
            Check(engine.Airlabs().ApiKey=="SELF-TEST-ONLY-KEY","AirLabs key preserved on update with unspecified key");
            Check(File.ReadAllText(Path.Combine(target,Installer.AirlabsRelative)).Contains("SELF-TEST-ONLY-KEY"),"Key restored to updated package");
            var configFile=Path.Combine(app,"bridge.json");
            var oldConfig=System.Text.Json.Nodes.JsonNode.Parse(File.ReadAllText(configFile))!.AsObject();
            oldConfig["PairingKey"]="0042";
            File.WriteAllText(configFile,oldConfig.ToJsonString());
            engine.Install(options,progress);
            using(var config=JsonDocument.Parse(File.ReadAllText(configFile)))
                Check(!config.RootElement.TryGetProperty("PairingKey",out _)&&engine.Config()!.HostKey==originalHostKey,"Remove legacy PIN and preserve simulator host key");
            Check(!engine.ConnectionDetails().Contains("0042"),"Omit legacy PIN from connection details");
            checks.Add("升级时移除旧配对码字段并保留模拟器密钥");
            Check(engine.State()?.WithLan==true,"Upgrade state");
            CheckImports(target,true);
            checks.Add("缺少入口的 CA/FO 载荷安装 LAN 时补齐 config 和 host 导入，顺序正确");
            Check(File.ReadAllText(Path.Combine(target,Installer.HostRelative,"lan-bridge-config.js")).Contains(port.ToString()),"Configured port");
            var xml=XDocument.Load(Path.Combine(cfgRoot,"exe.xml"));Check(xml.Root!.Elements("Launch.Addon").Count()==2,"Preserve other addon");
            Put(Path.Combine(source,htmlRelative),import+import+"<div>EFB</div>");
            engine.Install(options,progress);CheckImports(target,true);
            Check(engine.Config()!.HostKey==originalHostKey,"Preserve simulator host key");
            xml=XDocument.Load(Path.Combine(cfgRoot,"exe.xml"));Check(xml.Root!.Elements("Launch.Addon").Count()==2,"No duplicate autostart");
            checks.Add("EFB 升级到 LAN、重复安装、端口和模拟器密钥保留、自动启动项合并");
            var state=engine.State()!;
            File.WriteAllText(Path.Combine(app,"install-state.json"),JsonSerializer.Serialize(new{state.CommunityPath,state.SimConfigPath,OriginalBackup=Path.Combine(root,"missing-backup"),HadPackage=true,ShortcutPath=(string?)null}));
            engine.Install(options,progress);Check(engine.State()!.WithLan&&engine.Config()!.HostKey==originalHostKey,"Legacy upgrade");checks.Add("兼容旧安装记录，忽略已移除的备份字段并保留模拟器密钥");
            var listener=new TcpListener(IPAddress.Loopback,0);listener.Start();var occupied=((IPEndPoint)listener.LocalEndpoint).Port;
            try{var failed=false;try{engine.Install(options with{Port=occupied},progress);}catch(IOException){failed=true;}Check(failed,"Port conflict must fail");Check(engine.Config()!.Port==port,"Port conflict must not mutate configuration");}finally{listener.Stop();}
            checks.Add("端口占用时停止安装且保留原配置");
            Put(Path.Combine(target,"old-install-marker.txt"),"Do not restore");
            var broken=new Installer(bundle,app,false,checkpoint:_=>throw new IOException("Injected copy failure"));
            var failedInstall=false;try{broken.Install(options,progress);}catch(IOException e){failedInstall=e.Message.Contains(Ui.T("文件可能已部分更新，请排除原因后重新安装。"));}
            Check(failedInstall&&!File.Exists(Path.Combine(target,"old-install-marker.txt")),"No rollback; report incomplete install");
            Check(!Directory.EnumerateDirectories(Path.Combine(app,"staging")).Any(),"Temporary payload cleaned after failure");
            engine.Install(options,progress);checks.Add("安装失败明确提示重新安装，清理临时载荷，重试可完成");
            var newPort=FreePort();engine.ApplyPort(newPort);Check(engine.Config()!.Port==newPort,"Port applied");
            using(var layout=JsonDocument.Parse(File.ReadAllText(Path.Combine(target,"layout.json"))))foreach(var item in layout.RootElement.GetProperty("content").EnumerateArray())Check(new FileInfo(Path.Combine(target,item.GetProperty("path").GetString()!)).Length==item.GetProperty("size").GetInt64(),"Layout sizes");
            checks.Add("图形管理器修改端口，更新原生配置及 layout.json");
            engine.Install(options with{Lan=false},progress);
            Check(engine.Airlabs().ApiKey=="SELF-TEST-ONLY-KEY","Key preserved when switching installation mode");
            engine.Install(options with{Lan=false,AirlabsApiKey=""},progress);Check(engine.Airlabs().ApiKey=="","Explicit empty key clears settings");
            CheckImports(target,false);
            Check(engine.State()?.WithLan==false&&!File.Exists(Path.Combine(app,"lEFB.exe")),"Downgrade service removed");
            xml=XDocument.Load(Path.Combine(cfgRoot,"exe.xml"));Check(xml.Root!.Elements("Launch.Addon").Single().Element("Name")!.Value=="Other Addon","Downgrade only removes owned entry");
            checks.Add("LAN 切回仅 EFB，移除服务和自己的启动项，保留其他软件");
            engine.Uninstall(progress);Check(!Directory.Exists(target),"Uninstall removes lEFB without restoring an old package");Check(engine.State()==null,"Uninstall state removed");
            Check(File.ReadAllText(Path.Combine(app,"backups"))=="Do not touch legacy backup storage","Unrecognized same-name backups file preserved");
            Check(File.ReadAllText(Path.Combine(community,"pmdg-aircraft-777","vendor.txt"))=="Vendor package stays intact","Vendor files untouched");
            checks.Add("安装不创建备份，保留异常同名 backups 文件；卸载仅移除 lEFB，保留厂商软件包");
            File.WriteAllText(Path.Combine(output,"gui-tests.json"),JsonSerializer.Serialize(new{passed=true,checks,log,fixture=root},new JsonSerializerOptions{WriteIndented=true}));return 0;
        } catch(Exception e){File.WriteAllText(Path.Combine(output,"gui-tests.json"),JsonSerializer.Serialize(new{passed=false,error=e.ToString(),checks,log,fixture=root},new JsonSerializerOptions{WriteIndented=true}));return 1;}
    }
    public static int Package(string bundle,string output) {
        output=Paths.Full(output);Directory.CreateDirectory(output);var root=Path.Combine(output,"full-package-"+Guid.NewGuid().ToString("N"));
        var community=Path.Combine(root,"Community");var sim=Path.Combine(root,"Config");var app=Path.Combine(root,"LocalAppData","lEFB");var menu=Path.Combine(root,"StartMenu","lEFB");
        Directory.CreateDirectory(community);Put(Path.Combine(sim,"UserCfg.opt"),"fixture");
        // The Debug test runner must exercise the actual release manager in the bundle.
        var manager=Path.Combine(Paths.Full(bundle),"lEFBSetup.exe");
        var engine=new Installer(Paths.Full(bundle),app,true,manager,menuOverride:menu);var lines=new List<string>();
        try {
            var thin=File.Exists(Path.Combine(bundle,"package/zzz-lEFB",ThinTablet.Adapter));
            const string model="pmdg-777-300ER";
            var native=Path.Combine(root,"Community2024","pmdg-aircraft-77w",ThinTablet.Tablet,model);
            if(thin){
                // Only this isolated fixture is written. A local native entry may be supplied for compatibility testing.
                var reference=Environment.GetEnvironmentVariable("LEFB_TEST_77W_TABLET");
                foreach(var side in new[]{"CA","FO"}){
                    var name="PMDGTablet"+side+".html";
                    var sample=$"<div data-tablet-side=\"{side.ToLowerInvariant()}\"></div>\n<script type=\"text/html\" import-script=\"/Pages/VCockpit/Instruments/PMDGTablet/{model}/PMDGTablet.js\"></script>";
                    Put(Path.Combine(native,name),reference==null?sample:File.ReadAllText(Path.Combine(reference,name)));
                }
                Put(Path.Combine(native,"PMDGTablet.js"),"// vendor fixture");
                Put(Path.Combine(native,"PMDGTablet.css"),".vendor-fixture{}");
                Put(Path.Combine(native,"Assets/icon.svg"),"<svg/>");
            }
            Put(Path.Combine(sim,"exe.xml"),"<SimBase.Document><Launch.Addon><Name>Other Addon</Name><Path>C:\\Other.exe</Path></Launch.Addon></SimBase.Document>");
            var port=FreePort();Task.Run(()=>engine.Install(new(community,sim,true,port,true,false),new Log(lines))).GetAwaiter().GetResult();
            Check(!engine.Running(),"Install registers autostart without launching the LAN service");
            Check(engine.State() is {WithLan:true,AutoStart:true},"Default install includes LAN and simulator autostart");
            var config = engine.Config()!;
            Check(config.BindAddress == "0.0.0.0", "Default install accepts LAN connections");
            // This fixture starts a real copy of the service and only uses loopback.
            config.BindAddress = IPAddress.Loopback.ToString();
            File.WriteAllText(Path.Combine(app, "bridge.json"), JsonSerializer.Serialize(config));
            var addon=XDocument.Load(Path.Combine(sim,"exe.xml")).Root!.Elements("Launch.Addon").Single(x=>(string?)x.Element("Name")==Installer.LaunchName);
            Check((string?)addon.Element("CommandLine")=="--sim-start"&&(string?)addon.Element("Disabled")=="False","Simulator autostart entry remains enabled");
            Check((string?)addon.Element("Path")==Path.Combine(app,"lEFB.exe")&&config.PackagePath==Path.Combine(community,"zzz-lEFB"),"Renamed launch and package paths");
            var fixedManager = Path.Combine(app, "manager", "lEFBSetup.exe");
            var previous = engine.State()!;
            Check(previous.ManagerPath == fixedManager && File.Exists(fixedManager), "Fresh install uses fixed manager path");
            var staleManager = Path.Combine(app, "manager", "ABCDEF012345", "EfbV2Setup.exe");
            Put(staleManager, "old hash-layout installer");
            previous.ManagerPath = staleManager;
            File.WriteAllText(Path.Combine(app, "install-state.json"), JsonSerializer.Serialize(previous));
            Put(fixedManager, "previous executable at fixed destination");
            Put(Path.Combine(app,"backups","old-version","payload"),"obsolete");
            Put(Path.Combine(app,"navigraph","browser-profile-chrome","Default","Cache","data"),"cache");
            Put(Path.Combine(app,"navigraph","browser-profile-chrome","Default","Local Storage","token.fixture"),"keep session");
            engine.Start();
            Check(engine.Running(),"Real service start");
            Put(Path.Combine(app,"web","navigraph-app.js"),"obsolete app");Put(Path.Combine(app,"web","navigraph-app.css"),"obsolete style");
            Put(Path.Combine(app,"navigraph.json"),"{\"ClientId\":\"preserve-local-config\"}");
            Task.Run(()=>engine.Install(new(community,sim,true,port,true,false),new Log(lines))).GetAwaiter().GetResult();
            Check(!engine.Running(),"Update also leaves LAN service stopped until simulator start");
            Check(engine.State()!.ManagerPath == fixedManager && !Directory.Exists(Path.GetDirectoryName(staleManager)),
                "Upgrade migrates old hash manager record and removes obsolete copy");
            Check(Directory.GetFileSystemEntries(Path.GetDirectoryName(fixedManager)!).Single() == fixedManager,
                "Manager directory contains only the fixed executable");
            using (var sourceExe = File.OpenRead(manager))
            using (var installedExe = File.OpenRead(fixedManager))
                Check(System.Security.Cryptography.SHA256.HashData(sourceExe).SequenceEqual(System.Security.Cryptography.SHA256.HashData(installedExe)),
                    "Update replaced the fixed manager with the current executable");
            dynamic shell = Activator.CreateInstance(Type.GetTypeFromProgID("WScript.Shell")!)!;
            dynamic link = shell.CreateShortcut(Path.Combine(menu, Installer.ManagerShortcutName + ".lnk"));
            try { Check(string.Equals((string)link.TargetPath, fixedManager, StringComparison.OrdinalIgnoreCase)
                    && (string)link.Arguments == "--manage", "Start Menu opens the fixed manager in management mode"); }
            finally { System.Runtime.InteropServices.Marshal.FinalReleaseComObject(link); System.Runtime.InteropServices.Marshal.FinalReleaseComObject(shell); }
            Check(!Directory.Exists(Path.Combine(app,"backups")),"Update removes old backups");
            Check(!File.Exists(Path.Combine(app,"navigraph","browser-profile-chrome","Default","Cache","data"))&&File.ReadAllText(Path.Combine(app,"navigraph","browser-profile-chrome","Default","Local Storage","token.fixture"))=="keep session","Update cleans cache and preserves login storage");
            engine.Start();
            Check(!File.Exists(Path.Combine(app,"web","navigraph-app.js"))&&!File.Exists(Path.Combine(app,"web","navigraph-app.css")),"Retired Navigraph app files removed during upgrade");
            Check(File.ReadAllText(Path.Combine(app,"navigraph.json")).Contains("preserve-local-config"),"Dormant local configuration preserved");
            var target=Path.Combine(community,"zzz-lEFB");CheckImports(target,true);
            if(thin){
                using var http=new HttpClient {BaseAddress=new Uri($"http://127.0.0.1:{port}/assets/Pages/VCockpit/Instruments/PMDGTablet/{model}/")};
                Check(http.GetStringAsync("PMDGTablet.css").Result==".vendor-fixture{}","Native CSS fallback");
                Check(http.GetStringAsync("Assets/icon.svg").Result=="<svg/>","Native icon fallback");
                Check(http.GetAsync("PMDGTablet.js").Result.StatusCode==HttpStatusCode.NotFound,"Vendor scripts stay in the simulator");
                using var manifest=JsonDocument.Parse(File.ReadAllText(Path.Combine(target,"manifest.json")));
                var overrides=manifest.RootElement.GetProperty("globally_overriden_base_sim_files").EnumerateArray().Select(x=>x.GetString()).ToArray();
                foreach(var side in new[]{"CA","FO"}){
                    var entry="PMDGTablet"+side+".html";
                    var sub=Path.Combine(ThinTablet.Tablet,model,entry);
                    var html=File.ReadAllText(Path.Combine(target,sub));
                    Check(overrides.Contains("\\"+sub.Replace('/','\\'))&&overrides.Length==2,"Explicit CA/FO overrides only");
                    Check(html.Split("/lefb-tablet.js").Length==2&&html.Split("/PMDGTablet.js").Length==2&&
                          html.IndexOf("/lefb-tablet.js",StringComparison.Ordinal)<html.IndexOf("/PMDGTablet.js",StringComparison.Ordinal),"Adapter and original script order");
                    Check(!File.ReadAllText(Path.Combine(native,entry)).Contains("lefb-tablet.js"),"Vendor entry untouched");
                }
                var originalEntry=Path.Combine(native,"PMDGTabletCA.html");
                var oldEntry=File.ReadAllText(originalEntry);
                try{
                    File.WriteAllText(originalEntry,"incompatible native entry");
                    bool rejected=false;
                    try{engine.Install(new(community,sim,true,port,true,false),new Log(lines));}catch(IOException){rejected=true;}
                    Check(rejected&&engine.Running()&&File.Exists(Path.Combine(target,ThinTablet.Adapter)),"Reject incompatible update and recover running bridge");
                }finally{File.WriteAllText(originalEntry,oldEntry);}
            }
            using(var http=new System.Net.Http.HttpClient{Timeout=TimeSpan.FromSeconds(5)})Check(http.GetStringAsync($"http://127.0.0.1:{port}/health").GetAwaiter().GetResult().Contains("EFB v2 LAN"),"Real service HTTP");
            Check(File.Exists(Path.Combine(menu,Installer.ManagerShortcutName+".lnk")),"GUI shortcut");Check(File.Exists(engine.State()!.ManagerPath!),"Installed manager");
            Check(File.Exists(Path.Combine(menu,"Start lEFB.lnk")),"Bridge shortcut");
            var installed=engine.State()!;
            var marker=Path.Combine(community,"pmdg-tablet-v2","unrelated.txt");
            Put(marker,"separate package");
            Task.Run(()=>engine.Uninstall(new Log(lines))).GetAwaiter().GetResult();
            Check(!engine.Running()&&!Directory.Exists(target)&&engine.State()==null,"Direct uninstall stops the live service and removes the tablet and state");
            Check(installed.ServiceFiles.Length>0&&installed.ServiceFiles.All(f=>!File.Exists(Path.Combine(app,f))),"All installed service files removed");
            Check(!File.Exists(Path.Combine(menu,Installer.ManagerShortcutName+".lnk"))&&!File.Exists(Path.Combine(menu,"Start lEFB.lnk")),"Both shortcuts removed");
            Check(XDocument.Load(Path.Combine(sim,"exe.xml")).Root!.Elements("Launch.Addon").Single().Element("Name")!.Value=="Other Addon","Only lEFB autostart removed");
            Check(File.ReadAllText(marker)=="separate package"&&File.Exists(fixedManager)&&engine.Config()?.HostKey==config.HostKey&&File.Exists(Path.Combine(app,"installed-airports.json")),"Other packages, local preferences and manager retained");
            Task.Run(()=>engine.Install(new(community,sim,true,port,true,false),new Log(lines))).GetAwaiter().GetResult();
            Check(engine.Config()?.HostKey==config.HostKey&&Directory.Exists(target),"Reinstall uses preserved settings");
            Task.Run(()=>engine.Install(new(community,sim,false,port,false,false),new Log(lines))).GetAwaiter().GetResult();
            Check(!engine.Running()&&!File.Exists(Path.Combine(app,"lEFB.exe")),"Real service stopped and removed");
            Check(!Directory.Exists(Path.Combine(target,Installer.HostRelative)),"Pure EFB package");CheckImports(target,false);
            Check((Directory.GetFiles(target,"PMDGTablet.js",SearchOption.AllDirectories).Length==0)==thin,"Native bundle present only in legacy mode");
            Task.Run(()=>engine.Uninstall(new Log(lines))).GetAwaiter().GetResult();Check(!Directory.Exists(target),"Fresh installation removed");
            Check(!Directory.Exists(Path.Combine(app,"backups")),"No backups with real payload");
            File.WriteAllText(Path.Combine(output,"gui-package-test.json"),JsonSerializer.Serialize(new{passed=true,checks=new[]{"完整发行载荷安装","安装与更新保持服务停止、注册随模拟器自动启动","所有 CA/FO 页面导入各一次且配置先加载，仅 EFB 模式全部移除","真实服务启动和 HTTP 检查","后台线程生成 GUI 和服务快捷方式","管理器复制到用户目录","LAN 切回仅 EFB并停止真实进程","运行中直接卸载，核验所有服务文件、快捷方式和自启动项均已移除，保留其他插件、管理器与设置，重装后再次卸载"},fixture=root,lines},new JsonSerializerOptions{WriteIndented=true}));return 0;
        } catch(Exception e){File.WriteAllText(Path.Combine(output,"gui-package-test.json"),JsonSerializer.Serialize(new{passed=false,error=e.ToString(),fixture=root,lines},new JsonSerializerOptions{WriteIndented=true}));return 1;}
        finally{engine.Stop();}
    }
    sealed class Log(List<string> lines):IProgress<string>{public void Report(string value)=>lines.Add(value);}
}
