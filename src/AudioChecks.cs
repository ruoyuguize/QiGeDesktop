#if QIGE_CHECKS
namespace QiGe;

internal static class AudioChecks {
    static readonly AudioDevice Phones=new(Id:"out-headset",Name:"USB 扬声器");
    static readonly AudioDevice Mic=new(Id:"in-headset",Name:"耳机麦克风");
    static readonly AudioDevice Screen=new(Id:"out-display",Name:"显示器");
    static readonly AudioPreset Pair=new(){Name="耳机",Key="Left",Output=Phones,Input=Mic};

    // Distinct communications defaults catch rollbacks that restore only media.
    sealed class Fake:IAudioEndpoints {
        readonly AudioDevice[] outputs={new(Id:"out-old",Name:Phones.Name),Screen,Phones};
        readonly AudioDevice[] inputs={new(Id:"in-old",Name:"桌面麦克风"),new(Id:"in-chat",Name:"通话麦克风"),Mic};
        internal readonly string[] Playback={"out-old","out-old",Screen.Id};
        internal readonly string[] Recording={"in-old","in-old","in-chat"};
        internal readonly List<(string id,int role)> Writes=new();
        internal bool FailMic,IgnoreRestore,IgnoreCommunication;
        public AudioDevice[] Devices(bool capture)=>capture?inputs:outputs;
        public string Default(bool capture,int role)=>(capture?Recording:Playback)[role];
        public void Set(string id,int role){
            Writes.Add((id,role));
            if(FailMic&&id==Mic.Id&&role==1)throw new IOException("模拟麦克风断开");
            if((IgnoreRestore&&id=="out-old")||(IgnoreCommunication&&role==2))return;
            if(inputs.Any(d=>d.Id==id))Recording[role]=id;
            else if(outputs.Any(d=>d.Id==id))Playback[role]=id;
            else throw new ArgumentException("未知端点");
        }
    }
    static InvalidOperationException? Failure(Fake api,AudioPreset preset){
        try{AudioState.Apply(api,preset);return null;}
        catch(InvalidOperationException ex){return ex;}
    }
    static bool Invalid(Action action){
        try{action();return false;}
        catch(InvalidDataException){return true;}
    }

    internal static void Run(Action<bool,string> expect){
        var api=new Fake();
        var before=AudioState.Read(api);
        bool Restored(Fake f)=>f.Playback.SequenceEqual(before.Playback)&&f.Recording.SequenceEqual(before.Recording);
        var unplugged=new AudioDevice(Id:"missing",Name:Phones.Name);
        expect(Failure(api,Pair with{Input=unplugged})!=null&&Failure(api,Pair with{Output=unplugged})!=null&&
            api.Writes.Count==0&&Restored(api),"任一音频端点离线时不写入另一端，不回退到同名设备");
        expect(Failure(api,new AudioPreset())!=null&&api.Writes.Count==0&&!before.Active(new AudioPreset()),
            "未绑定设备的方案不会生效");
        var selected=AudioState.Apply(api,Pair with{Output=new AudioDevice(Id:"OUT-HEADSET",Name:"旧名称")});
        expect(selected.Active(Pair)&&api.Writes.Count==6&&Enumerable.Range(0,3).All(role=>
            api.Writes.Contains((Phones.Id,role))&&api.Writes.Contains((Mic.Id,role))),
            "同名扬声器按端点 ID 匹配，输出和输入均切换系统、多媒体、通信三个角色");
        api.Writes.Clear();
        expect(AudioState.Apply(api,Pair).Active(Pair)&&api.Writes.Count==0,"当前方案再次触发不重复设置默认设备");

        var display=new AudioPreset{Name="显示器",Key="Up",Output=Screen};
        api=new Fake();
        expect(AudioState.Apply(api,display).Active(display)&&api.Recording.SequenceEqual(before.Recording)&&
            api.Writes.All(w=>w.id==Screen.Id),"仅切换显示器播放，保留麦克风各角色原值");
        api=new Fake();
        var micOnly=Pair with{Output=null};
        expect(AudioState.Apply(api,micOnly).Active(micOnly)&&api.Playback.SequenceEqual(before.Playback)&&
            api.Writes.All(w=>w.id==Mic.Id),"仅切换麦克风，保留扬声器各角色原值");
        api.Writes.Clear();
        expect(AudioState.Apply(api,Pair).Active(Pair)&&api.Writes.All(w=>w.id==Phones.Id),
            "配对切换跳过已符合目标的麦克风");
        api=new Fake{FailMic=true};
        expect(Failure(api,Pair)?.InnerException is IOException&&Restored(api),
            "麦克风部分写入后失败，按角色回滚已切换的输出和输入");
        api=new Fake{FailMic=true,IgnoreRestore=true};
        expect(Failure(api,Pair)?.Message.Contains("未能还原")==true&&!Restored(api),
            "系统忽略还原请求时提示用户核对默认设备");
        api=new Fake{IgnoreCommunication=true};
        expect(Failure(api,Pair)!=null&&Restored(api),"系统静默忽略通信角色时读回校验失败并恢复原设备");


        Shortcuts(expect,display);
        CheckOptions(expect,display);
    }

    static void Shortcuts(Action<bool,string> expect,AudioPreset display){
        var left=AudioShortcut.Parse("Left");
        var up=AudioShortcut.Parse("Up");
        var hide=AudioShortcut.Hide("G");
        var nextKey=AudioShortcut.Parse("Shift+Ctrl+H");
        expect(left==new AudioShortcut(3,0x25)&&up==new AudioShortcut(3,0x26)&&
            AudioShortcut.Parse("Right")==new AudioShortcut(3,0x27)&&AudioShortcut.Parse("Down")==new AudioShortcut(3,0x28)&&
            AudioShortcut.Parse("1")==new AudioShortcut(3,'1')&&AudioShortcut.Parse("").Empty,
            "旧版方向键与数字按 Ctrl+Alt 解析，空键保留仅按钮模式");
        expect(nextKey.Code=="Ctrl+Shift+H"&&nextKey==AudioShortcut.FromMessage((nint)(('H'<<16)|6))&&
            AudioShortcut.Parse("F24")==new AudioShortcut(0,0x87)&&AudioShortcut.Parse("Alt+NumAdd")==new AudioShortcut(1,107)&&
            nextKey.Id!=AudioShortcut.Parse("Ctrl+H").Id&&AudioShortcut.Parse("Alt+Ctrl+Left")==left,
            "自定义组合键规范化并对应系统按键消息，修饰键参与编号");
        expect(new[]{"G","Shift+A","Ctrl+Ctrl+G","Ctrl+","Win+P","Ctrl+Alt+Delete","Alt+F4","F12","Ctrl+F12"}
            .All(code=>Invalid(()=>AudioShortcut.Parse(code))),"拒绝裸字母、重复或缺少主键、系统保留组合");

        var start=new AudioOptions{Presets=new[]{Pair,display}};
        var edited=start.Change(0,Pair with{Key=nextKey.Code});
        var disabled=start with{Enabled=false};
        var held=new HashSet<AudioShortcut>();
        var blocked=new HashSet<AudioShortcut>();
        var calls=new List<AudioShortcut>();
        int Register(AudioShortcut key){
            calls.Add(key);
            return blocked.Contains(key)||!held.Add(key)?1409:0;
        }
        void Release(AudioShortcut key){
            if(!held.Remove(key))throw new InvalidOperationException("重复注销模拟音频快捷键");
        }
        using var keys=new AudioBindings(Register,Release);
        keys.Apply(disabled,hide);
        expect(keys.Check(disabled,0,hide,hide)!=""&&keys.Check(disabled,0,up,hide)!=""&&
            Invalid(()=>keys.Apply(disabled.Change(0,Pair with{Key=hide.Code}),hide,disabled))&&calls.Count==0,
            "禁用时同样拦截与隐藏格子及其他音频组的键位冲突");
        blocked.Add(nextKey);
        expect(keys.Check(disabled,0,nextKey,hide)!=""&&Invalid(()=>keys.Apply(edited with{Enabled=false},hide,disabled))&&
            held.Count==0,"禁用时预检系统冲突，拒绝保存被占用的组合");
        blocked.Clear();calls.Clear();
        keys.Apply(edited with{Enabled=false},hide,disabled);
        expect(calls.SequenceEqual(new[]{nextKey})&&held.Count==0&&!keys.Lookup(nextKey,out _),"禁用时可编辑快捷键，预检成功后立即释放");

        keys.Apply(start,hide);
        bool Original()=>held.SetEquals(new[]{left,up})&&keys.Lookup(left,out var index)&&index==0&&!keys.Lookup(nextKey,out _);
        expect(Original()&&keys.Check(start,0,nextKey,hide)==""&&Original(),"检查新组合时原有全局快捷键继续有效");
        blocked.Add(nextKey);
        bool saved=false;
        expect(Invalid(()=>keys.Apply(edited,hide,start,()=>saved=true))&&!saved&&Original(),
            "预检后组合被其他程序抢占，保留旧键且不保存");
        blocked.Clear();
        bool failed=false;
        try{keys.Apply(edited,hide,start,()=>throw new IOException("模拟配置不可写"));}
        catch(IOException){failed=true;}
        expect(failed&&Original(),"音频配置保存失败仅释放新注册的组合");
        keys.Apply(edited,hide,start,()=>saved=true);
        expect(saved&&held.SetEquals(new[]{nextKey,up})&&!keys.Lookup(left,out _),"改键保存成功后释放旧键");
        calls.Clear();
        keys.Apply(edited.Remove(0),hide,edited);
        expect(calls.Count==0&&held.SetEquals(new[]{up})&&keys.Lookup(up,out var row)&&row==0,
            "删除前一组时保留后一组的快捷键注册并更新行号");
        keys.Apply(disabled,hide);
        expect(held.Count==0&&!keys.Lookup(up,out _),"关闭全局快捷键后不响应旧消息");
        blocked.Add(left);
        keys.Apply(start,hide);
        expect(keys.Conflict(0)!=""&&keys.Conflict(1)==""&&held.SetEquals(new[]{up}),
            "启动时单个组合冲突不影响其余方案");
        blocked.Clear();
        keys.Apply(start,hide);
        expect(Original()&&keys.Conflict(0)=="","重新尝试可恢复原先冲突的按键");
    }

    static void CheckOptions(Action<bool,string> expect,AudioPreset display){
        // Keep fixture files separate from all other --verify settings.
        var original=Store.Dir;
        try{
            Store.Dir=Path.Combine(original,"音频-"+Guid.NewGuid().ToString("N"));
            var initial=AudioOptions.Load();
            var saved=initial.Change(0,Pair).Change(2,display);
            expect(initial.Version==2&&initial.Presets.Length==3&&initial.Presets.All(p=>!p.Assigned)&&
                Invalid(()=>saved.Change(1,Pair))&&Invalid(()=>initial.Change(1,initial.Presets[1] with{Key="Alt+Ctrl+Left"}))&&
                Invalid(()=>saved.Change(0,Pair with{Key="G"}))&&Invalid(()=>saved.Change(0,Pair with{Name=" "})),
                "初始三组独立保存，已绑定及空组都拒绝重复组合、无效键和空白名称");
            saved.Save();
            expect(AudioOptions.Load().Presets.SequenceEqual(saved.Presets),"音频快捷键与配对端点写入独立配置后可准确读回");
            var buttons=saved.Change(0,Pair with{Key=""}).Change(2,display with{Key=""}) with{Enabled=false};
            buttons.Save();
            var loaded=AudioOptions.Load();
            expect(!loaded.Enabled&&loaded.Presets.SequenceEqual(buttons.Presets)&&!File.Exists(Store.Config),
                "多个方案可仅用按钮，保存覆盖后保留开关、端点和名称，不写入桌面布局");

            var more=saved.Add().Add();
            expect(more.Presets.Length==5&&more.Presets.Skip(3).All(p=>!p.Assigned&&p.Key=="")&&
                more.Presets[3].Name!=more.Presets[4].Name&&more.Remove(4).Remove(3).Presets.SequenceEqual(saved.Presets),
                "连续添加的空组名称不同，删除后其余顺序和设置不变");
            var empty=saved.Remove(0).Remove(0).Remove(0);
            empty.Save();
            var reopened=AudioOptions.Load();
            expect(reopened.Presets.Length==0&&reopened.Add().Presets.Length==1,
                "删除全部音频组后重新读取仍为空，允许重新添加");

            var fourth=new AudioPreset{Name="自定义",Key="Down"};
            AudioOptions Legacy(AudioPreset last){
                var rows=new[]{Pair,new AudioPreset{Name="音箱",Key="Left"},display,last};
                Store.WriteText(AudioOptions.FileName,System.Text.Json.JsonSerializer.Serialize(
                    new{Enabled=false,Presets=rows},Store.Json));
                return AudioOptions.Load();
            }
            var upgraded=Legacy(fourth);
            expect(upgraded.Version==2&&!upgraded.Enabled&&upgraded.Presets.Length==3&&upgraded.Presets[0]==Pair&&
                upgraded.Presets[1].Key==""&&upgraded.Presets[2]==display,
                "旧配置升级移除未改动的第四组，冲突时保留已绑定键并清空闲置组的重复键");
            expect(new[]{fourth with{Name="游戏"},fourth with{Key="2"},fourth with{Input=Mic}}
                .All(item=>Legacy(item).Presets.Last()==item),"旧版第四组改名、改键或绑定设备时均保留");
            saved.Add().Change(3,fourth).Save();
            expect(AudioOptions.Load().Presets.Last()==fourth,"新版主动创建的同名第四组不重复迁移");
        }finally{Store.Dir=original;}
    }
}
#endif
