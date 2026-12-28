namespace QiGe;

// This predicate is used exclusively by the marquee inside a tile.
internal sealed partial class Manager {
    internal static bool InSelection(bool was,bool hit,ModifierKeys keys)=>
        (keys&ModifierKeys.Control)!=0?was!=hit:(keys&ModifierKeys.Shift)!=0?was||hit:hit;
}
