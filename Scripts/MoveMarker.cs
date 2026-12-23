using Godot;

namespace Cybin;

// Feedback for a move order on the ground, in the style of MOBA games: four arrowheads around the
// clicked point close in on it while a ring tightens around it, then everything fades out and a small
// flash marks the exact spot. It lives under half a second and frees itself.
public partial class MoveMarker : Node3D
{
	public const float Duration = .45f, StartRadius = 1.5f, EndRadius = .28f;
	public Color Color = Visuals.Cyan;
	private readonly Node3D[] _arrows = new Node3D[4];
	private StandardMaterial3D _arrowMaterial = null!, _ringMaterial = null!, _dotMaterial = null!;
	private MeshInstance3D _ring = null!, _dot = null!;
	private float _time;

	public static MoveMarker Play(Node3D parent, Vector3 at, Color color)
	{
		var marker = new MoveMarker { Color = color, Position = new(at.X, .12f, at.Z) };
		parent.AddChild(marker);
		return marker;
	}

	private static StandardMaterial3D Glow(Color color) => new()
	{
		AlbedoColor = color, Transparency = BaseMaterial3D.TransparencyEnum.Alpha,
		ShadingMode = BaseMaterial3D.ShadingModeEnum.Unshaded, CullMode = BaseMaterial3D.CullModeEnum.Disabled
	};

	public override void _Ready()
	{
		_arrowMaterial = Glow(Color.Lightened(.25f));
		_ringMaterial = Glow(new Color(Color, .8f));
		_dotMaterial = Glow(new Color(1, 1, 1, 0));
		var arm = new BoxMesh { Size = new(.46f, .03f, .11f) };
		for (int i = 0; i < 4; i++)
		{
			// Each arrowhead is a flat "V" whose tip points at the centre (-Z of its pivot).
			var pivot = new Node3D { RotationDegrees = new(0, i * 90, 0) };
			AddChild(pivot);
			var arrow = new Node3D { Position = new(0, 0, StartRadius) };
			pivot.AddChild(arrow);
			foreach (float side in new[] { 1f, -1f })
				arrow.AddChild(new MeshInstance3D
				{
					Mesh = arm, MaterialOverride = _arrowMaterial, CastShadow = GeometryInstance3D.ShadowCastingSetting.Off,
					Position = new(side * .176f, 0, .148f), RotationDegrees = new(0, -40 * side, 0)
				});
			_arrows[i] = arrow;
		}
		_ring = new MeshInstance3D
		{
			Mesh = new TorusMesh { InnerRadius = .93f, OuterRadius = 1, Rings = 40, RingSegments = 4 },
			MaterialOverride = _ringMaterial, CastShadow = GeometryInstance3D.ShadowCastingSetting.Off, Scale = new(StartRadius, .05f, StartRadius)
		};
		AddChild(_ring);
		_dot = new MeshInstance3D
		{
			Mesh = new CylinderMesh { TopRadius = .22f, BottomRadius = .22f, Height = .02f, RadialSegments = 16 },
			MaterialOverride = _dotMaterial, CastShadow = GeometryInstance3D.ShadowCastingSetting.Off
		};
		AddChild(_dot);
	}

	public override void _Process(double delta)
	{
		_time += (float)delta;
		float t = Mathf.Min(1, _time / Duration);
		// The arrows rush in and slow down as they reach the point (ease out), fading over the second half.
		float closing = 1 - Mathf.Pow(1 - t, 3);
		float radius = Mathf.Lerp(StartRadius, EndRadius, closing);
		foreach (var arrow in _arrows)
		{
			arrow.Position = new(0, 0, radius);
			arrow.Scale = Vector3.One * Mathf.Lerp(1.15f, .75f, closing);
		}
		_arrowMaterial.AlbedoColor = new Color(_arrowMaterial.AlbedoColor, t < .5f ? 1 : 1 - (t - .5f) * 2);
		float ring = Mathf.Lerp(StartRadius * .8f, EndRadius * .8f, closing);
		_ring.Scale = new(ring, .05f, ring);
		_ringMaterial.AlbedoColor = new Color(_ringMaterial.AlbedoColor, .8f * (1 - t));
		// The flash lights up as the arrows arrive and fades as they vanish.
		float flash = t < .6f ? t / .6f : 1 - (t - .6f) / .4f;
		_dotMaterial.AlbedoColor = new Color(Color.Lightened(.6f), .9f * flash);
		_dot.Scale = new(Mathf.Lerp(.4f, 1.3f, closing), 1, Mathf.Lerp(.4f, 1.3f, closing));
		if (t >= 1) QueueFree();
	}
}
