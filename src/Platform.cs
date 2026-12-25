#if NETFRAMEWORK
namespace System.Runtime.CompilerServices {
    internal static class IsExternalInit {}
}
#endif

namespace QiGe {
    internal static class Platform {
        [DllImport("kernel32.dll")] internal static extern long GetTickCount64();
        [DllImport("kernel32.dll")] internal static extern int GetCurrentProcessId();
        internal static int Clamp(int value,int min,int max)=>Math.Max(min,Math.Min(value,max));
        internal static double Clamp(double value,double min,double max)=>Math.Max(min,Math.Min(value,max));

        internal static bool Absolute(string path){
            static bool Slash(char c)=>c=='\\'||c=='/';
            return !string.IsNullOrEmpty(path)&&path.Length>=2&&
                ((Slash(path[0])&&Slash(path[1]))||
                (path.Length>=3&&path[1]==':'&&Slash(path[2])&&
                    (path[0] is >= 'A' and <= 'Z' or >= 'a' and <= 'z')));
        }
        internal static string TrimEnd(string path)=>
            path.Length>Path.GetPathRoot(path)!.Length?path.TrimEnd('\\','/'):path;

        // Match the simple '*' and '?' rules in a tile without a regex or filesystem access.
        internal static bool Matches(string pattern,string name){
            int n=0,p=0,star=-1,retry=0;
            while(n<name.Length){
                if(p<pattern.Length&&pattern[p]=='*'){star=p++;retry=n;continue;}
                if(p<pattern.Length&&(pattern[p]=='?'||char.ToUpperInvariant(pattern[p])==char.ToUpperInvariant(name[n]))){
                    p++;n++;continue;
                }
                if(star==-1)return false;
                p=star+1;n=++retry;
            }
            while(p<pattern.Length&&pattern[p]=='*')p++;
            return p==pattern.Length;
        }

        internal static IEnumerable<FileSystemInfo> Entries(DirectoryInfo folder,bool recursive,CancellationToken token=default){
            var skip=FileAttributes.Hidden|FileAttributes.System;
            if(recursive)skip|=FileAttributes.ReparsePoint;
            var pending=new Stack<DirectoryInfo>();
            pending.Push(folder);
            while(pending.Count!=0){
                token.ThrowIfCancellationRequested();
                var current=pending.Pop();
                IEnumerator<FileSystemInfo> iter;
                try{
                    if(recursive&&current!=folder&&(current.Attributes&skip)!=0)continue;
                    iter=current.EnumerateFileSystemInfos().GetEnumerator();
                }catch(Exception e)when(recursive&&(e is IOException or UnauthorizedAccessException)){continue;}
                using(iter)
                while(true){
                    token.ThrowIfCancellationRequested();
                    FileSystemInfo entry;
                    try{
                        if(!iter.MoveNext())break;
                        entry=iter.Current;
                        if((entry.Attributes&skip)!=0)continue;
                    }catch(Exception e)when(recursive&&(e is IOException or UnauthorizedAccessException)){break;}
                    yield return entry;
                    if(recursive&&entry is DirectoryInfo dir)pending.Push(dir);
                }
            }
        }
#if NETFRAMEWORK
        internal static async Task WaitAsync(this Task task,TimeSpan timeout){
            if(await Task.WhenAny(task,Task.Delay(timeout))!=task)throw new TimeoutException();
            await task;
        }
        internal static bool Remove<T>(this Dictionary<string,T> dict,string key,out T value){
            if(!dict.TryGetValue(key,out value))return false;
            return dict.Remove(key);
        }
#endif
    }
}
