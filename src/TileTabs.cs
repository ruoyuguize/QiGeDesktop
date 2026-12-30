namespace QiGe;

// Paths remains the single source of truth for the desktop, shell menus,
// file watchers and backups. Membership follows the same positions so an
// in-place rename or desktop path migration does not move an item to a new page.
internal sealed class TileTabs {
    internal const int Limit=12,TitleLimit=24;
    public List<TileTab> Pages {get;set;}=new();
    public int Current {get;set;}
    public List<int> Membership {get;set;}=new();
    internal int PageAt(int i)=>i>=0&&i<Membership.Count&&Membership[i]>=0&&Membership[i]<Pages.Count?Membership[i]:0;
}

internal sealed class TileTab {
    public string Title {get;set;}="";
    public int Sort {get;set;}
}

internal sealed partial class Tile {
    internal int ActiveTab=>Tabs?.Current??0;
    internal IEnumerable<string> PagePaths=>Tabs is { } tabs
        ?Paths.Where((_,i)=>tabs.PageAt(i)==tabs.Current):Paths;

    internal void NormalizePaths(HashSet<string> seen){
        if(Mapped){Paths=new();Tabs=null;return;}
        if(Tabs is {} tabs){
            if(tabs.Pages==null||tabs.Pages.Count is <2 or >TileTabs.Limit||
               tabs.Pages.Any(p=>p==null||string.IsNullOrWhiteSpace(p.Title)||p.Title.Length>TileTabs.TitleLimit))
                throw new InvalidDataException("标签页数据无效，请检查布局文件。");
            foreach(var p in tabs.Pages){
                p.Title=p.Title.Trim();
                p.Sort=Platform.Clamp(p.Sort,0,3);
            }
            tabs.Current=Platform.Clamp(tabs.Current,0,tabs.Pages.Count-1);
            tabs.Pages[tabs.Current].Sort=Sort;
            tabs.Membership??=new();
        }
        var valid=new List<string>(Paths.Count);
        var pages=Tabs==null?null:new List<int>(Paths.Count);
        for(int i=0;i<Paths.Count;i++){
            if(string.IsNullOrWhiteSpace(Paths[i])||!seen.Add(Paths[i]))continue;
            valid.Add(Paths[i]);pages?.Add(Tabs!.PageAt(i));
        }
        Paths=valid;
        if(Tabs!=null)Tabs.Membership=pages!;
    }
    internal void AppendPath(string path,int tab){
        Paths.Add(path);Tabs?.Membership.Add(tab);
    }
    internal bool Unlink(string path){
        bool changed=false;
        for(int i=Paths.Count-1;i>=0;i--){
            if(!Profile.Eq(Paths[i],path))continue;
            Paths.RemoveAt(i);Tabs?.Membership.RemoveAt(i);changed=true;
        }
        return changed;
    }
    // Drag-in appends accepted paths at the tail first, then inserts that
    // exact range next to a visible anchor, preserving other pages' order.
    internal void InsertTail(int tail,int count,int at){
        static void Insert<T>(List<T> values,int from,int n,int to){
            var incoming=values.GetRange(from,n);
            values.RemoveRange(from,n);
            values.InsertRange(to,incoming);
        }
        Insert(Paths,tail,count,at);
        if(Tabs!=null)Insert(Tabs.Membership,tail,count,at);
    }
    internal bool SelectTab(int page){
        if(Tabs is not {} tabs||page<0||page>=tabs.Pages.Count||page==tabs.Current)return false;
        tabs.Pages[tabs.Current].Sort=Sort;
        tabs.Current=page;Sort=tabs.Pages[page].Sort;
        return true;
    }
    internal bool SetTabName(int page,string name){
        name=name.Trim();
        if(Mapped||name.Length is <1 or >TileTabs.TitleLimit)return false;
        if(Tabs!=null&&Tabs.Pages.Where((_,i)=>i!=page).Any(p=>Profile.Eq(name,p.Title)))return false;
        if(page>=0){
            if(Tabs==null||page>=Tabs.Pages.Count)return false;
            Tabs.Pages[page].Title=name;return true;
        }
        if(Tabs==null){
            Tabs=new TileTabs{Membership=Enumerable.Repeat(0,Paths.Count).ToList()};
            Tabs.Pages.Add(new TileTab{Title=name=="首页"?"默认":"首页",Sort=Sort});
        }
        if(Tabs.Pages.Count>=TileTabs.Limit)return false;
        Tabs.Pages.Add(new TileTab{Title=name});
        return SelectTab(Tabs.Pages.Count-1);
    }
    internal bool MergeTab(int page){
        if(Tabs is not {} tabs||page<0||page>=tabs.Pages.Count)return false;
        // Closing a tab always keeps its contents, including offline paths.
        // Prefer the preceding page, or the next page for the first tab.
        if(tabs.Current==page)SelectTab(page==0?1:page-1);
        if(tabs.Current>page)tabs.Current--;
        tabs.Pages.RemoveAt(page);
        if(tabs.Pages.Count==1){Tabs=null;return true;}
        for(int i=0;i<tabs.Membership.Count;i++)
            if(tabs.Membership[i]>=page&&tabs.Membership[i]>0)tabs.Membership[i]--;
        return true;
    }
    internal bool MoveToTab(IEnumerable<string> paths,int destination){
        if(Tabs is not {} tabs||destination==tabs.Current||destination<0||destination>=tabs.Pages.Count)return false;
        var moving=paths.Distinct(StringComparer.OrdinalIgnoreCase).ToArray();
        if(moving.Length==0)return false;
        var current=PagePaths.ToHashSet(StringComparer.OrdinalIgnoreCase);
        if(!moving.All(current.Contains))return false;
        foreach(var p in moving){Unlink(p);AppendPath(p,destination);}
        SelectTab(destination);
        return true;
    }
}
