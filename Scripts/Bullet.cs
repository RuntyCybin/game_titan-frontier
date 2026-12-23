using Godot;

namespace Cybin;

// A visible round: a short glowing slug that flies from the muzzle to the point where it hits, then
// calls OnHit and disappears. With ArcHeight > 0 it is a lobbed shell: it climbs steeply, peaks, and
// drops onto the target, pointing along its path the whole way.
public partial class Bullet : Node3D
{
	public Vector3 End;
	public float Speed = 70, Length = .6f, Width = .09f, ArcHeight;
	public Color Tint = Colors.White;
	public System.Action? OnHit;
	private Vector3 _start;
	private float _time, _duration;
	private bool _done;

	public override void _Ready()
	{
		// Hot white-yellow core tinted by the team colour, so shots still read as friendly or enemy.
		var core = Tint.Lerp(new Color("fff3c4"), .55f);
		var slug = Visuals.Box(this, new(Width, Width, Length), new(0, 0, -Length / 2), core, true);
		slug.CastShadow = GeometryInstance3D.ShadowCastingSetting.Off;
		_start = Position;
		_duration = Mathf.Max(.02f, _start.DistanceTo(End) / Speed);
		if (_start.DistanceTo(End) > .01f) LookAt(ArcHeight > 0 ? PathPoint(.02f) : End);
	}

	// Straight line plus a parabola on top: zero at both ends, ArcHeight at the middle.
	private Vector3 PathPoint(float t) => _start.Lerp(End, t) + Vector3.Up * (4 * ArcHeight * t * (1 - t));

	public override void _PhysicsProcess(double delta)
	{
		if (_done) return;
		_time += (float)delta;
		float t = Mathf.Min(_time / _duration, 1);
		var next = PathPoint(t);
		if (ArcHeight > 0)
		{
			// Face the direction of travel (the model points along -Z); on the way down this tips the nose over.
			var heading = next - Position;
			if (heading.LengthSquared() > 1e-6f) LookAt(next + heading, Mathf.Abs(heading.Normalized().Y) > .99f ? Vector3.Forward : Vector3.Up);
		}
		Position = next;
		if (t < 1) return;
		_done = true;
		OnHit?.Invoke();
		QueueFree();
	}
}
