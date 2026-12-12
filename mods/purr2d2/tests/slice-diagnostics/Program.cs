using Purr2D2.Core;

static void Check(bool value, string message) { if (!value) throw new Exception(message); }
SliceTimeline.Reset();
Check(SliceTimeline.Describe().Contains("Last 0 finished cuts"), "no cut yet is described without steps");
SliceTimeline? last = null;
for (int i = 0; i < 40; i++)
{
    last = SliceTimeline.Start("contact", "Part " + i);
    last.Mark(SliceMark.Captured); last.Tick(); last.Mark(SliceMark.Committed); last.Finish("cut");
}
Check(SliceTimeline.Latest().Count() == 32 && SliceTimeline.Latest().First() == last, "a bounded number of cuts is kept, newest first");
double captured = last!.Ms(SliceMark.Captured), committed = last.Ms(SliceMark.Committed);
Check(captured >= 0 && committed >= captured && last.Frame(SliceMark.Captured) == 0 && last.Frame(SliceMark.Committed) == 1
    && double.IsNaN(last.Ms(SliceMark.Isolated)), "steps keep their time and frame; a step that never came has none");
last.Mark(SliceMark.Captured);
Check(last.Ms(SliceMark.Captured) == captured, "the first time a step is reached counts");
var refused = SliceTimeline.Start("rock", "Rock"); refused.Finish("displaced: no mesh"); refused.Finish("cut");
SliceTimeline.Start("tree", "Tree");
string summary = SliceTimeline.Describe();
Check(refused.Outcome == "displaced: no mesh" && summary.Contains("Last 30 finished cuts") && summary.Contains("Captured:")
    && summary.Contains("Committed:") && !summary.Contains("Isolated:") && summary.Contains("rock Rock: displaced: no mesh") && !summary.Contains("running"),
    "the summary has the steps of finished cuts and what happened to the others");
Console.WriteLine("Slice timeline checks passed.");
