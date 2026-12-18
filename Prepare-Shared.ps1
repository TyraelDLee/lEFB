param([Parameter(Mandatory=$true)][string]$InstrumentsPath, [switch]$AuthProbe, [string]$ThinImportsFile)
$ErrorActionPreference='Stop'
. (Join-Path $PSScriptRoot 'installer/Common.ps1')
$source=Join-Path $PSScriptRoot 'shared'
$instruments=[IO.Path]::GetFullPath($InstrumentsPath)
$tablet=Join-Path $instruments 'PMDGTablet'

$dist=[IO.Path]::GetFullPath((Join-Path $PSScriptRoot 'dist'))+[IO.Path]::DirectorySeparatorChar
if(-not $instruments.StartsWith($dist,[StringComparison]::OrdinalIgnoreCase)){throw 'Shared preparation is restricted to build outputs'}
$shared=Join-Path $instruments 'lEFB/shared'
# Static Inter 4.001 from google/fonts ofl/inter, optical size 14, weights 400/600/700.
# Keep the license with the fonts, including in builds made without any aircraft installed.
foreach ($font in 'Inter-Regular.ttf','Inter-SemiBold.ttf','Inter-Bold.ttf','OFL.txt') {
    if (!(Test-Path -LiteralPath (Join-Path $source "Assets/Fonts/$font") -PathType Leaf)) {
        throw "Missing bundled Inter resource: $font"
    }
}
New-Item -ItemType Directory -Path $shared -Force | Out-Null
if ($ThinImportsFile) {
    foreach ($file in Get-ChildItem -LiteralPath $source -Recurse -File -Force) {
        $rel=[IO.Path]::GetRelativePath($source,$file.FullName).Replace('\','/')
        if ($rel -match '(^|/)\.|/(airlabs-settings|installed-airports)\.json$') {continue}
        if (!$AuthProbe -and $rel.StartsWith('simbrief-auth-probe/')) {continue}
        $to=Join-Path $shared $rel
        New-Item -ItemType Directory -Path (Split-Path $to) -Force | Out-Null
        Copy-Item -LiteralPath $file.FullName -Destination $to
    }
} else {
    Get-ChildItem -LiteralPath $source -Force | Copy-Item -Destination $shared -Recurse -Force
}
$prefix='/Pages/VCockpit/Instruments/lEFB/shared'
$wrapper=@'
function installRemoteApps(bus) {
    if (typeof Dashboard !== 'undefined' && typeof DualMap !== 'undefined' && typeof Navigraph !== 'undefined')
        installPmdgMapStartup(Dashboard, DualMap, Navigraph.auth);
    // PMDG's core initializer skips Settings when Navigraph initialization
    // rejects/times out. Read the existing simulator store before forms render.
    // Never replace saved values with a separate defaults/backup store.
    if (typeof Settings !== 'undefined' && !Settings.settings_initialized && typeof Settings.initialize === 'function') {
        try {
            Settings.initialize();
            ScreenManager.initializeBrightness(getTabletSide());
        } catch (_) { console.warn('PMDG settings initialization could not complete.'); }
    }
    // Read/commit view state only; PMDG remains responsible for its map engine.
    const mapKeys = new WeakMap(); let mapSerial = 0;
    const nativeMap = node => {
        const dual = typeof Dashboard !== 'undefined' && Dashboard.dualMap;
        const map = dual && dual.leafletMapInstance;
        return map && map.getContainer() === node ? {dual, map} : null;
    };
    const mapView = item => {
        const {dual,map} = item, center = map.getCenter(), zoom = map.getZoom();
        const bearing = map.getBearing ? map.getBearing() : 0;
        if (!mapKeys.has(map)) mapKeys.set(map, String(++mapSerial));
        const source = dual.selectedMap, locked = !!dual.isLocationLocked || !map.dragging.enabled();
        return {kind:'map',key:JSON.stringify([mapKeys.get(map),source,zoom,bearing,locked]),source,locked,lat:center.lat,lon:center.lng,zoom,bearing,minZoom:Number(dual.min_zoom)||3,maxZoom:Number(dual.max_zoom)||18};
    };
    let lanRoute = [], lanRouteVersion = 0, routeSegments, routeLength = -1, routeLast, routeFromBus = false;
    const routePoint = p => ({lat:Number(p.lat),lon:Number(p.lon == null ? p.lng : p.lon),ident:String(p.ident || '').slice(0,24),stage:String(p.stage || 'CRZ')});
    if (bus && typeof bus.getSubscriber==='function') bus.getSubscriber().on('waypoint_data').handle(value => {
        if (!Array.isArray(value)) return;
        lanRoute = value.slice(0,2000).map(routePoint).filter(p => Number.isFinite(p.lat) && Number.isFinite(p.lon));
        lanRouteVersion++;routeFromBus=true;
    });
    window.PMDGLanViewAdapter = {
        navigation: () => {
            const dual = typeof Dashboard !== 'undefined' && Dashboard.dualMap;
            const map = dual && dual.leafletMapInstance;
            const segments = dual && dual.leafletpolylinesegments;
            // Recover a plan imported before this adapter subscribed, and detect
            // plan removal without walking native SVG/DOM on every sample.
            if (segments && (segments !== routeSegments || segments.length !== routeLength || segments[segments.length-1] !== routeLast)) {
                routeSegments=segments; routeLength=segments.length; routeLast=segments[segments.length-1];
                if (!routeFromBus || !segments.length) {
                lanRoute=[];
                for (const segment of segments) for (const p of segment.getLatLngs()) {
                    if (lanRoute.length >= 2000) break;
                    const point=routePoint(p), prior=lanRoute[lanRoute.length-1];
                    if (Number.isFinite(point.lat) && Number.isFinite(point.lon) && (!prior || point.lat!==prior.lat || point.lon!==prior.lon)) lanRoute.push(point);
                }
                lanRouteVersion++;
                if(!segments.length)routeFromBus=false;
                }
            }
            const lat=Number(SimVar.GetSimVarValue('PLANE LATITUDE','degree latitude'));
            const lon=Number(SimVar.GetSimVarValue('PLANE LONGITUDE','degree longitude'));
            const heading=Number(SimVar.GetSimVarValue('PLANE HEADING DEGREES TRUE','degree'));
            const path=dual && dual.cachedAircraftIcon && dual.cachedAircraftIcon.options.html;
            const match=typeof path==='string' && path.match(/<path\s+d="([^"]+)"/);
            const view=map ? mapView({dual,map}) : null;
            if (view) {view.mode=dual.NGSource;view.theme=dual.NGTheme;view.orientation=dual.mapOrientation;}
            return {aircraft:{lat,lon,heading,valid:Number.isFinite(lat)&&Number.isFinite(lon)&&Math.abs(lat)<=90&&Math.abs(lon)<=180},view,routeVersion:lanRouteVersion,route:lanRoute,icon:match ? match[1] : ''};
        },
        read: node => {
            const item = nativeMap(node); if (item) return mapView(item);
            if (node.id === 'efb_navigraph_chart_container_scroll' && typeof Charts !== 'undefined') {
                const image = document.getElementById('efb_navigraph_chart_image');
                return {kind:'chart',key:JSON.stringify([Charts.selected_chart && Charts.selected_chart.id,Charts.current_zoom,image && image.style.width,image && image.style.height]),identity:String(Charts.selected_chart && Charts.selected_chart.id || ''),zoom:Number(Charts.current_zoom),minZoom:Number(Charts.min_zoom)||1,maxZoom:Number(Charts.max_zoom)||1000};
            }
            return null;
        },
        commitMap: (node, value) => {
            const item = nativeMap(node); if (!item) return false;
            const view = mapView(item);
            if (view.locked || view.key !== value.key || view.zoom !== value.zoom || Math.abs(view.bearing-value.bearing)>0.00001) return false;
            item.map.stop();
            item.map.setView([value.lat,value.lon],view.zoom,{animate:false});
            const center = item.map.getCenter(); item.dual.center = {lat:center.lat,lon:center.lng};
            return true;
        },
        commitChartZoom: (node,value) => {
            if (node.id!=='efb_navigraph_chart_container_scroll' || typeof Charts==='undefined' || typeof Charts.setZoom!=='function') return false;
            const image=document.getElementById('efb_navigraph_chart_image'),view=window.PMDGLanViewAdapter.read(node);
            if (!image || !image.naturalWidth || !view || view.key!==value.key || value.zoom<view.minZoom || value.zoom>view.maxZoom) return false;
            Charts.setZoom(image.naturalWidth*value.zoom/100-image.clientWidth);
            if(Math.abs(Number(Charts.current_zoom)-value.zoom)>.02)return false;
            node.scrollLeft=value.x;node.scrollTop=value.y;
            return true;
        },
        commitMapZoom: (node,value) => window.PMDGLanViewAdapter.commitCamera(node,value,true),
        commitCamera: (node, value, allowPmdg=false) => {
            const item=nativeMap(node); if (!item) return false;
            const view=mapView(item);
            if ((!allowPmdg && view.source!=='navigraph') || value.zoom<(Number(item.dual.min_zoom)||3) || value.zoom>(Number(item.dual.max_zoom)||18)) return false;
            const expected=JSON.parse(value.key), current=JSON.parse(view.key);
            // Absolute geographic coordinates remain valid while the aircraft
            // turns. Reject replaced maps, changed scale/lock, but not bearing drift.
            if (!Array.isArray(expected) || [0,1,2,4].some(index=>expected[index]!==current[index])) return false;
            item.map.stop();
            const center=view.locked ? item.dual.aircraft_location : value;
            item.map.setView([center.lat,center.lon],value.zoom,{animate:false});
            const actual=item.map.getCenter();item.dual.center={lat:actual.lat,lon:actual.lng};
            item.dual.zoom=item.map.getZoom();item.dual.forceNextUpdate=true;
            return true;
        }
    };
    // Reuse PMDG's bundled SDK for on-demand IniJetway/SimBrief location reads.
    let jetwayLoader, jetwaySession, jetwayAirports = [], airportRead = Promise.resolve();
    window.PMDGSharedApps.install(bus, {
        side: getTabletSide(),
        screenOn: () => ScreenManager.isScreenOn(),
        unfocus: () => Focuser.unfocusView(null),
        importSimbrief: () => {
            const button = document.getElementById('efb_dashboard_requestsimbrief');
            if (!button || typeof button.onclick !== 'function') throw new Error('PMDG import is not ready. Use Request Data from Simbrief in the EFB app.');
            if (button.disabled) throw new Error('PMDG import is already busy. Wait for it to finish.');
            if (!Settings.simbrief_id || Settings.simbrief_id === 'NONE') throw new Error('Set your SimBrief alias in PMDG EFB Preferences, then use Request Data from Simbrief.');
            // Invoke PMDG's own request, UI updates and aircraft transfer once.
            // Do not navigate away or bypass its normal CommBus workflow.
            button.click();
        },
        currentAirport: (lat, lon) => {
            const task = airportRead.then(async () => {
            if (!jetwayLoader) jetwayLoader = new FacilityLoader(FacilityRepository.getRepository(bus));
            if (!jetwaySession) jetwaySession = await jetwayLoader.startNearestSearchSession(FacilitySearchType.Airport);
            const result = await jetwaySession.searchNearest(lat, lon, 3704, 1);
            jetwayAirports = jetwayAirports.filter(icao => !(result.removed || []).includes(icao));
            for (const icao of result.added || []) if (!jetwayAirports.includes(icao)) jetwayAirports.push(icao);
            return jetwayAirports.length ? jetwayLoader.getFacility(FacilityType.Airport, jetwayAirports[0], AirportFacilityDataFlags.Gates) : null;
            });
            airportRead = task.catch(() => {});
            return task;
        }
    });
}

'@
$wrapper += [Environment]::NewLine + (Get-Content -LiteralPath (Join-Path $PSScriptRoot 'thin/pmdg-map-startup.js') -Raw -Encoding UTF8) + [Environment]::NewLine
$imports=@()
foreach($style in @('fonts.css','apps.css','landing-analysis/landing-analysis.css','jetways/jetways.css','simbrief/simbrief.css')){$imports+='<link rel="stylesheet" href="'+$prefix+'/'+$style+'" />'}
foreach($script in @('landing-analysis/core.js','landing-analysis/host.js','landing-analysis/ui.js','jetways/controller.js','jetways/ui.js','simbrief/availability.js','simbrief/core.js','simbrief/api.js','simbrief/routes.js','simbrief/tools.js','simbrief/ui.js','apps.js')){$imports+='<script type="text/html" import-script="'+$prefix+'/'+$script+'"></script>'}
if($AuthProbe){
    $imports+='<link rel="stylesheet" href="'+$prefix+'/simbrief-auth-probe/probe.css" />'
    foreach($script in @('controller.js','ui.js')){$imports+='<script type="text/html" import-script="'+$prefix+'/simbrief-auth-probe/'+$script+'"></script>'}
}
if ($ThinImportsFile) {
    $adapter = Get-Content -LiteralPath (Join-Path $PSScriptRoot 'thin/bootstrap.js') -Raw -Encoding UTF8
    Write-Utf8 (Join-Path $shared 'lefb-tablet.js') ("(function () {" + [Environment]::NewLine + $wrapper + [Environment]::NewLine + $adapter + [Environment]::NewLine + "})();")
    $imports += '<script type="text/html" import-script="'+$prefix+'/lefb-tablet.js"></script>'
    Write-Utf8 $ThinImportsFile ($imports -join [Environment]::NewLine)
    return
}
foreach($model in Get-ChildItem -LiteralPath $tablet -Directory -Filter 'pmdg-*'){
    $js=Join-Path $model.FullName 'PMDGTablet.js'
    $text=Get-Content -LiteralPath $js -Raw -Encoding UTF8
    $start=$text.IndexOf('function installGsxRemoteHost(bus)')
    if($start -lt 0){$start=$text.IndexOf('function installRemoteApps(bus)')}
    $end=$text.IndexOf('class PMDGTablet extends BaseInstrument',$start)
    if($start -lt 0 -or $end -lt $start){throw "Unknown extension integration in $js"}
    Write-Utf8 $js ($text.Substring(0,$start)+$wrapper+$text.Substring($end))
    $css=Join-Path $model.FullName 'PMDGTablet.css'
    $text=Get-Content -LiteralPath $css -Raw -Encoding UTF8
    $start=$text.IndexOf('#remote-app-launchers {')
    if($start -ge 0){Write-Utf8 $css ($text.Substring(0,$start))}
    foreach($html in Get-ChildItem -LiteralPath $model.FullName -File -Filter 'PMDGTablet*.html'){
        $text=Get-Content -LiteralPath $html.FullName -Raw -Encoding UTF8
        # Remove legacy and prior shared imports so -ReusePackage stays idempotent.
        $text=[regex]::Replace($text,'(?im)^.*(?:<link|<script)[^\r\n]*(?:landing-analysis/|/shared/)[^\r\n]*(?:\r?\n|$)','')
        $needle='<script type="text/html" import-script="/Pages/VCockpit/Instruments/PMDGTablet/'+$model.Name+'/PMDGTablet.js"></script>'
        if(-not $text.Contains($needle)){throw "Model script import not found: $html"}
        Write-Utf8 $html.FullName ($text.Replace($needle,($imports -join "`r`n")+"`r`n"+$needle))
    }
    foreach($name in @('remoteClient','beyondatc_toolbar','landing-analysis','remote-drag-scroll.js')){
        $target=[IO.Path]::GetFullPath((Join-Path $model.FullName $name))
        if(-not $target.StartsWith($tablet+[IO.Path]::DirectorySeparatorChar,[StringComparison]::OrdinalIgnoreCase)){throw 'Unsafe duplicate cleanup path'}
        if(Test-Path -LiteralPath $target){Remove-Item -LiteralPath $target -Recurse -Force}
    }
}
