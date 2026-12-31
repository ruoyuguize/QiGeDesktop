// Run through measure-tile-refresh.ps1. The same harness can load an older
// installed build. No real desktop, profile, Shell icon reader or input events.
using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Reflection;
using System.Windows;
using System.Windows.Controls;

internal static class TileRefreshBench {
    const BindingFlags Instance=BindingFlags.Instance|BindingFlags.Public|BindingFlags.NonPublic;
    static Window pane;
    static WrapPanel panel;
    static MethodInfo render;
    static FieldInfo path;
    static int samples;
    static void Draw(string[] files){
        render.Invoke(pane,new object[]{files,null});
        panel.Measure(new Size(360,Double.PositiveInfinity));
        panel.Arrange(new Rect(0,0,360,panel.DesiredSize.Height));
    }
    static void Measure(string name,string[] left,string[] right,bool empty=false){
        var elapsed=new List<double>();
        var allocated=new List<double>();
        int gen0=0,kept=0;
        for(int i=-2;i<samples;i++){
            var list=empty||i%2==0?left:right;
            if(empty)Draw(new string[0]);
            var previous=new HashSet<object>(panel.Children.Cast<object>());
            var memory=AppDomain.CurrentDomain.MonitoringTotalAllocatedMemorySize;
            int gen=GC.CollectionCount(0);
            var timer=Stopwatch.StartNew();
            Draw(list);
            timer.Stop();
            if(i<0)continue;
            elapsed.Add(timer.Elapsed.TotalMilliseconds);
            allocated.Add((AppDomain.CurrentDomain.MonitoringTotalAllocatedMemorySize-memory)/1024d);
            gen0+=GC.CollectionCount(0)-gen;
            if(panel.Children.Count!=list.Length)throw new Exception("Incorrect item count");
            for(int j=0;j<list.Length;j++){
                var child=panel.Children[j];
                if((string)path.GetValue(child)!=list[j])throw new Exception("Incorrect order");
                if(j<16&&((Border)child).Child==null)throw new Exception("Incomplete initial rows");
                if(previous.Contains(child))kept++;
            }
        }
        elapsed.Sort();allocated.Sort();
        Console.WriteLine(String.Format(CultureInfo.InvariantCulture,
            "{0},{1},{2:F3},{3:F3},{4:F1},{5:F1},{6}",name,samples,
            elapsed[samples/2],elapsed[(int)Math.Ceiling(.9*samples)-1],
            allocated[samples/2],(double)kept/samples,gen0));
    }
    [STAThread] static int Main(string[] args){
        if(args.Length!=4)return 2;
        samples=int.Parse(args[2],CultureInfo.InvariantCulture);
        int count=int.Parse(args[3],CultureInfo.InvariantCulture);
        AppDomain.MonitoringIsEnabled=true;
        var assembly=Assembly.LoadFrom(args[0]);
        var dir=args[1];
        var all=Enumerable.Range(0,count+1).Select(i=>Path.Combine(dir,"tile-"+i.ToString("000")+".txt")).ToArray();
        if(!all.All(File.Exists))throw new Exception("Missing fixture");
        assembly.GetType("QiGe.Store",true).GetField("Dir",BindingFlags.Static|BindingFlags.NonPublic).SetValue(null,dir);
        var app=new Application{ShutdownMode=ShutdownMode.OnExplicitShutdown};
        var kind=assembly.GetType("QiGe.Manager",true);
        using(var manager=(IDisposable)Activator.CreateInstance(kind,Instance,null,new object[]{null,true,null,null},null)){
            var profile=kind.GetField("Config",Instance).GetValue(manager);
            var t=profile.GetType();
            t.GetProperty("FollowDesktopSize").SetValue(profile,false);
            t.GetProperty("AutoFold").SetValue(profile,false);
            var tile=t.GetMethod("NewGroup").Invoke(profile,new object[]{"Test",""});
            var type=assembly.GetType("QiGe.TileWindow",true);
            pane=(Window)Activator.CreateInstance(type,Instance,null,new object[]{tile,profile,manager,true},null);
            try{
                tile.GetType().GetProperty("Folder").SetValue(tile,dir);
                render=type.GetMethod("RenderContents",Instance);
                panel=(WrapPanel)type.GetField("items",Instance).GetValue(pane);
                path=assembly.GetType("QiGe.IconCard",true).GetField("Path",Instance);
                var normal=all.Take(count).ToArray();
                var replace=(string[])normal.Clone();replace[count/2]=all[count];
                var visible=(string[])normal.Clone();visible[1]=all[count];
                Console.WriteLine("Scenario,Trials,P50ms,P90ms,MedianAllocatedKiB,MeanRetainedCards,Gen0");
                Measure("from-empty",normal,normal,true);
                Measure("unchanged",normal,normal);
                Measure("replace-visible",normal,visible);
                Measure("replace-one",normal,replace);
                Measure("prepend-remove",normal,normal.Skip(1).ToArray());
                Measure("reverse",normal,normal.Reverse().ToArray());
            }finally{pane.Close();}
        }
        app.Shutdown();
        return 0;
    }
}
