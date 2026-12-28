using System.Text.Json;
namespace QiGe;

// Machine-local preferences are independent of desktop layout imports and undo.
internal sealed class TaskbarStyle {
    public bool Enabled {get;set;}
    public string Effect {get;set;}="clear";
    public string Color {get;set;}="#000000";
    public int Transparency {get;set;}=100;
    public int Blur {get;set;}=9;
    // 0.5.2 stored one on/off switch and an edge. Upgrade an enabled
    // strip to the pair, preserving an explicitly disabled scene. New
    // switches take precedence regardless of JSON property ordering.
    bool legacyLine=true;
    bool? top,bottom;
    public bool Line {get=>LineTop||LineBottom;set=>legacyLine=value;}
    public string LineEdge=>LineBottom&&!LineTop?"bottom":"top";
    public bool LineTop {get=>top??legacyLine;set=>top=value;}
    public bool LineBottom {get=>bottom??legacyLine;set=>bottom=value;}
    public int LineThickness {get;set;}=2;
    public int LineOpacity {get;set;}=90;
    // In the old renderer top clearance used clamp(LineGap - 3, 0, 4).
    // Clamp first to avoid overflowing when importing malformed values.
    // Only a missing side is migrated. Explicit zero is a valid preference.
    int? topGap,bottomGap;
    public int LineGap {get;set;}=5;
    public int LineTopGap {get=>topGap??(Platform.Clamp(LineGap,3,7)-3);set=>topGap=value;}
    public int LineBottomGap {get=>bottomGap??LineGap;set=>bottomGap=value;}
    public int IconLift {get;set;}=4;
    internal void Normalize(){
        Effect=Effect is "normal" or "clear" or "opaque" or "blur" or "acrylic"?Effect:"clear";
        if(Color==null||Color.Length!=7||Color[0]!='#'||!Color.Skip(1).All(Uri.IsHexDigit))Color="#000000";
        Transparency=Platform.Clamp(Transparency,0,100);
        Blur=Platform.Clamp(Blur,0,50);
        LineThickness=Platform.Clamp(LineThickness,1,4);
        LineOpacity=Platform.Clamp(LineOpacity,0,100);
        LineGap=Platform.Clamp(LineGap,0,12);
        if(topGap.HasValue)LineTopGap=Platform.Clamp(LineTopGap,0,8);
        if(bottomGap.HasValue)LineBottomGap=Platform.Clamp(LineBottomGap,0,12);
        IconLift=Platform.Clamp(IconLift,0,TaskbarLift.Maximum);
    }
    // COLORREF (BGR) plus an alpha byte, the format used by ACCENT_POLICY.
    internal uint Tint {
        get{
            var rgb=Convert.ToUInt32(Color.Substring(1),16);
            uint alpha=Effect=="opaque"?255u:(uint)((100-Transparency)*255+50)/100;
            if(Effect=="acrylic"&&alpha==0)alpha=1;
            return (alpha<<24)|((rgb&255)<<16)|(rgb&0xff00)|(rgb>>16);
        }
    }

}

internal sealed class TaskbarRule {
    public int Scene {get;set;}=2;
    public string Kind {get;set;}="process_name";
    public string Target {get;set;}="";
    // Reference an existing preset so edits to its colour or blur stay in sync.
    public int Active {get;set;}
    public int Inactive {get;set;}=-1;
    internal bool Valid=>Scene is 1 or 2 && Kind is "process_name" or "window_class" or "window_title" &&
        !string.IsNullOrWhiteSpace(Target)&&Target.Length<=260&&!Target.Any(char.IsControl)&&
        (Kind!="process_name"||TaskbarOptions.IsProcessName(Target))&&
        Active is >=0 and <7&&Inactive is >=-1 and <7;
}

internal sealed class TaskbarOptions {
    internal static string FileName=>Path.Combine(Store.Dir,"taskbar.json");
    internal static readonly string[] Keys={"desktop_appearance","visible_window_appearance","maximized_window_appearance",
        "start_opened_appearance","search_opened_appearance","task_view_opened_appearance","battery_saver_appearance"};
    public bool Enabled {get;set;}
    public bool ProtectBlankClicks {get;set;}=true;
    // Processing moves inside Explorer requires explicit opt-in, including on upgrade.
    public bool PreventRedock {get;set;}
    public string Ignore {get;set;}="";
    public TaskbarStyle[] Scenes {get;set;}=new TaskbarStyle[]{
        new(){Enabled=true},new(){Effect="blur",Color="#102D3E",Transparency=82,Blur=12},
        new(){Effect="acrylic",Color="#152833",Transparency=45},
        new(){Effect="normal"},new(){Effect="normal"},new(){Effect="normal"},
        new(){Effect="opaque",Color="#203242",Transparency=0}
    };
    public List<TaskbarRule> Rules {get;set;}=new();
    internal static bool IsProcessName(string value)=>value.Length>4&&value.Length<=255&&
        value.EndsWith(".exe",StringComparison.OrdinalIgnoreCase)&&value.IndexOfAny(Path.GetInvalidFileNameChars())<0;
    internal void Normalize(){
        var defaults=new TaskbarOptions();
        if(Scenes==null||Scenes.Length!=Keys.Length)Scenes=defaults.Scenes;
        for(int i=0;i<Keys.Length;i++){
            Scenes[i]??=defaults.Scenes[i];Scenes[i].Normalize();
        }
        Scenes[0].Enabled=true;
        Ignore??="";
        Rules??=new();
        Rules.RemoveAll(x=>x==null||!x.Valid);
    }
    internal static TaskbarOptions Read(string path){
        var options=JsonSerializer.Deserialize<TaskbarOptions>(File.ReadAllText(path),Store.Json)??throw new InvalidDataException();
        options.Normalize();
        return options;
    }
    internal static void Write(string path,string data){
        Directory.CreateDirectory(Path.GetDirectoryName(path)!);
        var temp=path+"."+Guid.NewGuid().ToString("N")+".tmp";
        try{
            File.WriteAllText(temp,data,new UTF8Encoding(false));
            if(File.Exists(path))File.Replace(temp,path,null,true);
            else File.Move(temp,path);
        }finally{if(File.Exists(temp))File.Delete(temp);}
    }
    internal HashSet<string> IgnoreList()=>new(Ignore.Split(';','；',',','，','\n','\r').Select(s=>s.Trim()).Where(IsProcessName)
        .Concat(new[]{"栖格桌面.exe","wallpaper32.exe","wallpaper64.exe"}),StringComparer.OrdinalIgnoreCase);
    internal int Choice(int scene,string process,string title,string windowClass,bool active){
        if(!Scenes[scene].Enabled)return 0;
        if(scene is not (1 or 2))return scene;
        var rule=Rules.FirstOrDefault(r=>r.Scene==scene&&(r.Kind switch{
            "window_title"=>title.Contains(r.Target),
            "window_class"=>r.Target==windowClass,
            _=>Profile.Eq(r.Target,process)
        }));
        return rule==null?scene:!active&&rule.Inactive>=0?rule.Inactive:rule.Active;
    }
}
