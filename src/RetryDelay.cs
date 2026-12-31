namespace QiGe;

// An operation has at most one outstanding retry. A real success resets the
// schedule; repeated failures never turn a dispatcher timer into a tight loop.
internal struct RetryDelay {
    int failures;
    long due;
    internal bool Pending=>failures!=0;
    internal bool Ready(long now)=>!Pending||now>=due;
    internal int Fail(long now){
        int delay=Math.Min(30000,1000<<Math.Min(failures,5));
        if(failures<6)failures++;
        due=now+delay;
        return delay;
    }
    internal void Reset()=>this=default;
}
