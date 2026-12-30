using System;
using System.Linq;
using OpenRA;
using OpenRA.Mods.Pw.Traits;
using OpenRA.Mods.Pw.Widgets;
using OpenRA.Primitives;

var target = new WPos(611 * 32, 588 * 32, 0);
var queue = new PwAttackAnnouncement();
Equal(0, queue.Markers.Count, "initially empty");
Equal(false, PwCompletionIndicators.CanShow(null, null), "spectator without local player");
Equal(true, queue.TryAdd(500, 10, target), "first attack");
Equal(new PwAttackAnnouncement.Marker(target, 10), queue.Markers.Single(), "fixed victim position");
var distant = target + new WVec(16 * 1024, 0, 0);
var boundary = target + new WVec(15 * 1024, 0, 0);
Equal(false, queue.TryAdd(10499, 150, distant), "global cooldown applies at another location");
Equal(false, queue.TryAdd(10500, 151, boundary + new WVec(-1, 15 * 1024 - 1, 0)), "diagonal attack within 15 cells");
Equal(false, queue.TryAdd(20499, 152, distant), "rejected nearby attack consumes cooldown");
Equal(true, queue.TryAdd(20500, 153, boundary), "exactly 15 cells allows a second marker");
Equal(2, queue.Markers.Count, "distant marker belongs to its own hit");
Equal(true, queue.TryAdd(30500, 170, target), "same location can reappear when original marker has retired");
Equal(2, queue.Markers.Count, "expired marker removed and independent marker retained");
Equal(new PwAttackAnnouncement.Marker(target, 170), queue.Markers[1], "repeated event starts its own animation");

// DEEP-026: marker lifetime is in world ticks, while cooldown uses wall time.
// Reuse the two D01 damage times from the archived paced_A trace.
var d01 = new PwAttackAnnouncement();
Equal(true, d01.TryAdd(2046, 50, target), "D01 opening hit");
Equal(false, d01.TryAdd(12045, 315, target), "expired marker cannot bypass the real-time gate");
Equal(true, d01.TryAdd(13545, 316, target), "D01 late hit after both gates");
Equal(new PwAttackAnnouncement.Marker(target, 316), d01.Markers.Single(), "only the new episode remains");

var full = new PwAttackAnnouncement();
for (var i = 0; i < 16; i++)
	Equal(true, full.TryAdd(i * 10000, 0, new WPos(i * 15 * 1024, 0, 0)), "available slot");
Equal(false, full.TryAdd(160000, 0, new WPos(240 * 1024, 0, 0)), "queue capacity");

var mapRect = new Rectangle(339, 480, 96, 96);
Equal(new int2(358, 498), ExposureRadarWidget.ProjectCell(new MPos(19, 18), new Rectangle(0, 0, 96, 96), mapRect, 1),
	"reference off-camera hit projection");
Equal(new int2(333, 439), ExposureRadarWidget.ProjectCell(new MPos(25, 30),
	new Rectangle(6, 12, 96, 96), new Rectangle(300, 408, 168, 168), 1.75f), "scaled and offset map");

int[] sides = [25, 23, 21, 19, 17, 15, 13, 11];
int[] rings = [3, 3, 3, 3, 3, 3, 2, 1];
Equal(-1, PwAttackAnnouncement.FrameAt(-1), "before first frame");
for (var age = 0; age < 160; age++)
{
	var frame = PwAttackAnnouncement.FrameAt(age);
	Equal(age / 2 % 8, frame, "every world tick across ten cycles");
	Equal(sides[frame], 2 * PwAttackAnnouncement.Radius(frame, 0) + 1, "outline side");
	Equal(rings[frame], PwAttackAnnouncement.RingCount(frame), "ring count");
	for (var ring = 1; ring < rings[frame]; ring++)
		Equal(PwAttackAnnouncement.Radius(frame, ring - 1) - 1, PwAttackAnnouncement.Radius(frame, ring), "one pixel per ring");
}

Equal(7, PwAttackAnnouncement.FrameAt(160), "last draw on retirement");
Equal(-1, PwAttackAnnouncement.FrameAt(161), "expired frame");
Equal(Color.FromArgb(156, 4, 0), PwAttackAnnouncement.RingColor(0), "dark red edge");
Equal(Color.FromArgb(255, 0, 0), PwAttackAnnouncement.RingColor(1), "red middle");
Equal(Color.FromArgb(255, 97, 8), PwAttackAnnouncement.RingColor(2), "orange-red inner edge");
Console.WriteLine("OPW30_MARKER_BEHAVIOR PASS");

// Measure the renderer's selection with a fixed clock origin and a 36 ms logical world tick.
const long firstDraw = 250 * TimeSpan.TicksPerMillisecond;
const long endpoint = 5683 * TimeSpan.TicksPerMillisecond;
const long phaseDuration = endpoint / 80;
var presentation = new ExposureRadarWidget.AttackMarkerPresentation();
Equal(-1, presentation.FrameForDraw(-1, firstDraw - 1), "no draw before admission");
Equal(0, presentation.FrameForDraw(0, firstDraw), "first draw anchors the clock");
Equal(12, PwAttackAnnouncement.Radius(0, 0), "first draw outer radius");
Equal(3, PwAttackAnnouncement.RingCount(0), "first draw outlines");

int LogicalAge(long elapsed) => (int)(elapsed / (36 * TimeSpan.TicksPerMillisecond));
for (var phase = 1; phase < 80; phase++)
{
	var phaseBoundary = phase * phaseDuration;
	Equal((phase - 1) % 8, presentation.FrameForDraw(LogicalAge(phaseBoundary - 1), firstDraw + phaseBoundary - 1), "before phase boundary");
	Equal(phase % 8, presentation.FrameForDraw(LogicalAge(phaseBoundary), firstDraw + phaseBoundary), "on phase boundary");
}

Equal(7, presentation.FrameForDraw(LogicalAge(endpoint - 1), firstDraw + endpoint - 1), "final phase before the endpoint");
Equal(7, presentation.FrameForDraw(LogicalAge(endpoint), firstDraw + endpoint), "retirement draw at 5683 ms");
Equal(-1, presentation.FrameForDraw(LogicalAge(endpoint + 1), firstDraw + endpoint + 1), "no draw after retirement");
Equal(-1, presentation.FrameForDraw(160, firstDraw + 5760 * TimeSpan.TicksPerMillisecond), "no second retirement at logical age 160");
Equal(-1, presentation.FrameForDraw(161, firstDraw + 5796 * TimeSpan.TicksPerMillisecond), "absent at age 161");

var lateRadar = new ExposureRadarWidget.AttackMarkerPresentation();
Equal(3, lateRadar.FrameForDraw(22, firstDraw), "late radar joins the current age instead of restarting");
Equal(-1, new ExposureRadarWidget.AttackMarkerPresentation().FrameForDraw(161, firstDraw), "expired marker cannot start a presentation");
var stalledRenderer = new ExposureRadarWidget.AttackMarkerPresentation();
Equal(0, stalledRenderer.FrameForDraw(0, firstDraw), "first draw before a render stall");
Equal(-1, stalledRenderer.FrameForDraw(161, firstDraw + endpoint), "logical expiry wins over a missed retirement draw");
Console.WriteLine("OPW30_MARKER_PRESENTATION_TIMING_FOCUSED PASS");

static void Equal<T>(T expected, T actual, string label)
{
	if (!Equals(expected, actual))
		throw new InvalidOperationException($"{label}: expected {expected}, got {actual}");
}
