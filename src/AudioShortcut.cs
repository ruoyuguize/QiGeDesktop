namespace QiGe;

// RegisterHotKey modifier bits and physical VKs, independent of UI language.
// The first release wrote bare arrow names and digits for Ctrl+Alt bindings.
internal readonly record struct AudioShortcut(uint Mods,uint Vk) {
    internal static readonly Dictionary<uint,string> Names=BuildNames();
    static Dictionary<uint,string> BuildNames(){
        var result=new Dictionary<uint,string>{
            [0x25]="Left",[0x27]="Right",[0x26]="Up",[0x28]="Down",
            [0x20]="Space",[0x24]="Home",[0x23]="End",[0x21]="PageUp",[0x22]="PageDown",
            [0x2D]="Insert",[0x2E]="Delete",[0x0D]="Enter",[0x08]="Backspace"
        };
        for(uint k='A';k<='Z';k++)result.Add(k,((char)k).ToString());
        for(uint k=0;k<10;k++){result.Add(48+k,k.ToString());result.Add(96+k,"Num"+k);}
        for(uint k=1;k<=24;k++)if(k!=12)result.Add(111+k,"F"+k);
        result.Add(106,"Num*");result.Add(107,"NumAdd");result.Add(109,"Num-");
        result.Add(110,"Num.");result.Add(111,"Num/");
        return result;
    }
    internal bool Empty=>Vk==0;
    internal int Id=>256+(int)(Mods*256+Vk);
    internal static AudioShortcut Hide(string letter)=>new(3,letter[0]);
    internal static AudioShortcut FromMessage(nint data)=>new((uint)data&15,(uint)data>>16);
    internal static string Label(uint k)=>k switch{
        0x25=>"←",0x27=>"→",0x26=>"↑",0x28=>"↓",0x20=>"空格",107=>"Num+",
        _=>Names.TryGetValue(k,out var name)?name:"请选择"
    };
    string Format(string key,string sep){
        var parts=new List<string>();
        if((Mods&2)!=0)parts.Add("Ctrl");
        if((Mods&1)!=0)parts.Add("Alt");
        if((Mods&4)!=0)parts.Add("Shift");
        parts.Add(key);
        return string.Join(sep,parts);
    }
    internal string Display=>Empty?"仅按钮":Format(Label(Vk)," + ");
    internal string Code=>Empty?"":Format(Names[Vk],"+");
    internal string Error {
        get{
            if(Empty)return Mods==0?"":"请选择主键。";
            if((Mods&~7u)!=0||Vk==0x7B||(Mods==3&&Vk==0x2E)||(Mods==1&&Vk==0x73))
                return "该组合由系统保留，请换一个快捷键。";
            if(!Names.ContainsKey(Vk))return "不支持这个按键，请从主键列表中选择。";
            if((Mods&3)==0&&Vk is not (>=0x70 and <=0x87))
                return "请搭配 Ctrl 或 Alt 使用，功能键可以单独使用。";
            return "";
        }
    }
    internal static AudioShortcut Parse(string value){
        if(value=="")return default;
        if(string.IsNullOrWhiteSpace(value))throw new InvalidDataException("音频快捷键无效。");
        var parts=value.Split('+');
        uint mods=0;
        for(int i=0;i<parts.Length-1;i++){
            uint bit=parts[i] switch{"Ctrl"=>2u,"Alt"=>1u,"Shift"=>4u,_=>0u};
            if(bit==0||(mods&bit)!=0)throw new InvalidDataException("音频修饰键无效。");
            mods|=bit;
        }
        string main=parts[parts.Length-1];
        var vk=Names.FirstOrDefault(p=>p.Value==main).Key;
        if(vk==0)throw new InvalidDataException("音频主键无效。");
        if(parts.Length==1&&(vk is >=0x25 and <=0x28 or >=48 and <=57))mods=3;
        var key=new AudioShortcut(mods,vk);
        if(key.Error!="")throw new InvalidDataException(key.Error);
        return key;
    }
}

// A registration belongs to a combination, not a row index. Deleting a row
// remaps the remaining IDs without taking down their global shortcuts.
internal sealed class AudioBindings:IDisposable {
    readonly Func<AudioShortcut,int> register;
    readonly Action<AudioShortcut> release;
    Dictionary<AudioShortcut,int> active=new();
    Dictionary<int,string> issues=new();
    internal AudioBindings(Func<AudioShortcut,int> register,Action<AudioShortcut> release){
        this.register=register;this.release=release;
    }
    internal string Conflict(int index)=>issues.TryGetValue(index,out string? error)?error:"";
    internal bool Lookup(AudioShortcut key,out int index)=>active.TryGetValue(key,out index);
    internal static int Owner(AudioOptions options,AudioShortcut key)=>
        key.Empty?-1:Array.FindIndex(options.Presets,p=>AudioShortcut.Parse(p.Key)==key);
    static string Failure(int error)=>error==1409?"已被系统或其他程序占用，请更换组合。":$"Windows 无法注册此快捷键（{error}）。";
    internal string Check(AudioOptions options,int index,AudioShortcut key,AudioShortcut hide){
        if(key.Error!=""||key.Empty)return key.Error;
        if(key==hide)return "与“临时隐藏全部格子”冲突。";
        int owner=Owner(options,key);
        if(owner>=0&&owner!=index)return $"已分配给“{options.Presets[owner].Name}”。";
        if(active.ContainsKey(key))return "";
        int error=register(key);
        if(error!=0)return Failure(error);
        release(key);
        return "";
    }
    // Acquire all new bindings before saving or releasing the previous ones.
    // If a key was taken while the dialog was open, keep the old configuration.
    internal void Apply(AudioOptions next,AudioShortcut hide,AudioOptions? previous=null,Action? persist=null){
        next.Validate();
        var target=new Dictionary<AudioShortcut,int>();
        var errors=new Dictionary<int,string>();
        var acquired=new List<AudioShortcut>();
        var configured=new HashSet<AudioShortcut>();
        if(previous!=null)foreach(var p in previous.Presets)configured.Add(AudioShortcut.Parse(p.Key));
        try{
            for(int i=0;i<next.Presets.Length;i++){
                var preset=next.Presets[i];
                var key=AudioShortcut.Parse(preset.Key);
                if(key.Empty)continue;
                bool needed=next.Enabled&&preset.Assigned;
                bool assigning=previous!=null&&!configured.Contains(key);
                if(!needed&&!assigning)continue;
                string problem="";
                if(key==hide)problem="与“临时隐藏全部格子”冲突。";
                else if(!active.ContainsKey(key)){
                    int error=register(key);
                    if(error!=0)problem=Failure(error);
                    else if(needed)acquired.Add(key);
                    else release(key); // Validate inactive bindings without reserving them.
                }
                if(problem!=""){
                    int old=previous==null?-1:Owner(previous,key);
                    if(previous!=null&&(old<0||!previous.Enabled||!previous.Presets[old].Assigned))
                        throw new InvalidDataException($"“{preset.Name}”的快捷键{problem}");
                    errors[i]=problem;
                }else if(needed)target.Add(key,i);
            }
            persist?.Invoke();
        }catch{
            foreach(var key in acquired)release(key);
            throw;
        }
        foreach(var key in active.Keys)if(!target.ContainsKey(key))release(key);
        active=target;issues=errors;
    }
    public void Dispose(){
        foreach(var key in active.Keys)release(key);
        active.Clear();issues.Clear();
    }
}
