using System;
using System.Linq;
using OpenRA;
using OpenRA.Mods.Pw.Traits;
using OpenRA.Primitives;

var target = new WPos(611 * 32, 588 * 32, 0);
var queue = new PwMinimapAttackIndicator();
Equal(0, queue.Markers.Count, "initially empty");
Equal(false, PwMinimapAttackIndicator.CanShow(null, null), "spectator without local player");
Equal(true, queue.TryAdd(500, 10, target), "first attack");
Equal(new PwMinimapAttackIndicator.Marker(target, 10), queue.Markers.Single(), "fixed victim position");
var distant = target + new WVec(16 * 1024, 0, 0);
var boundary = target + new WVec(15 * 1024, 0, 0);
Equal(false, queue.TryAdd(10499, 150, distant), "global cooldown applies at another location");
Equal(false, queue.TryAdd(10500, 151, boundary + new WVec(-1, 15 * 1024 - 1, 0)), "diagonal attack within 15 cells");
Equal(false, queue.TryAdd(20499, 152, distant), "rejected nearby attack consumes cooldown");
Equal(true, queue.TryAdd(20500, 153, boundary), "exactly 15 cells allows a second marker");
Equal(2, queue.Markers.Count, "distant marker belongs to its own hit");
Equal(true, queue.TryAdd(30500, 170, target), "same location can reappear when original marker has retired");
Equal(2, queue.Markers.Count, "expired marker removed and independent marker retained");
Equal(new PwMinimapAttackIndicator.Marker(target, 170), queue.Markers[1], "repeated event starts its own animation");

var full = new PwMinimapAttackIndicator();
for (var i = 0; i < 16; i++)
	Equal(true, full.TryAdd(i * 10000, 0, new WPos(i * 15 * 1024, 0, 0)), "available slot");
Equal(false, full.TryAdd(160000, 0, new WPos(240 * 1024, 0, 0)), "queue capacity");

var mapRect = new Rectangle(339, 480, 96, 96);
Equal(new int2(358, 498), PwMinimapAttackIndicator.Project(new MPos(19, 18), new Rectangle(0, 0, 96, 96), mapRect, 1),
	"reference off-camera hit projection");
Equal(new int2(333, 439), PwMinimapAttackIndicator.Project(new MPos(25, 30),
	new Rectangle(6, 12, 96, 96), new Rectangle(300, 408, 168, 168), 1.75f), "scaled and offset map");

int[] sides = [25, 23, 21, 19, 17, 15, 13, 11];
int[] rings = [3, 3, 3, 3, 3, 3, 2, 1];
Equal(-1, PwMinimapAttackIndicator.FrameAt(-1), "before first frame");
for (var age = 0; age < 160; age++)
{
	var frame = PwMinimapAttackIndicator.FrameAt(age);
	Equal(age / 2 % 8, frame, "every world tick across ten cycles");
	Equal(sides[frame], 2 * PwMinimapAttackIndicator.Radius(frame, 0) + 1, "outline side");
	Equal(rings[frame], PwMinimapAttackIndicator.RingCount(frame), "ring count");
	for (var ring = 1; ring < rings[frame]; ring++)
		Equal(PwMinimapAttackIndicator.Radius(frame, ring - 1) - 1, PwMinimapAttackIndicator.Radius(frame, ring), "one pixel per ring");
}

Equal(7, PwMinimapAttackIndicator.FrameAt(160), "last draw on retirement");
Equal(-1, PwMinimapAttackIndicator.FrameAt(161), "expired frame");
Equal(Color.FromArgb(156, 4, 0), PwMinimapAttackIndicator.RingColor(0), "dark red edge");
Equal(Color.FromArgb(255, 0, 0), PwMinimapAttackIndicator.RingColor(1), "red middle");
Equal(Color.FromArgb(255, 97, 8), PwMinimapAttackIndicator.RingColor(2), "orange-red inner edge");
Console.WriteLine("OPW30_MARKER_BEHAVIOR PASS");

static void Equal<T>(T expected, T actual, string label)
{
	if (!Equals(expected, actual))
		throw new InvalidOperationException($"{label}: expected {expected}, got {actual}");
}
