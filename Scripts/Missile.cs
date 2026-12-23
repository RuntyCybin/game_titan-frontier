using Godot;

namespace Cybin;

// A guided missile: flies at its target (following it if it moves), leaves a smoke trail TrailLength
// metres long, and deals its damage on impact. If the target dies first, the missile still flies to
// where it last saw it and bursts there harmlessly.
public partial class Missile : Node3D
{
	public const float Speed = 22, TrailLength = 5;
	// A smoke puff lives exactly as long as the missile takes to fly TrailLength: the trail is that long.
	public const float TrailLifetime = TrailLength / Speed;
	public Battlefield Battle = null!;
	public CombatEntity Source = null!;
	public CombatEntity? Target;
	public float Damage;
	public int Team;
	private Vector3 _aim;
	private bool _exploded;
	private Node3D _body = null!;
	private CpuParticles3D _smoke = null!;

	public override void _Ready()
	{
		Color accent = Team == 0 ? Visuals.Cyan : Visuals.Red;
		// The model points along -Z, the direction LookAt turns to face.
		_body = new Node3D();
		AddChild(_body);
		var casing = new MeshInstance3D { Mesh = new CylinderMesh { TopRadius = .09f, BottomRadius = .11f, Height = .9f, RadialSegments = 8 }, MaterialOverride = Visuals.Material(new Color("c9d3d6")), RotationDegrees = new(-90, 0, 0) };
		var tip = new MeshInstance3D { Mesh = new CylinderMesh { TopRadius = 0, BottomRadius = .09f, Height = .25f, RadialSegments = 8 }, MaterialOverride = Visuals.Material(accent, true), RotationDegrees = new(-90, 0, 0), Position = new(0, 0, -.57f) };
		var flame = new MeshInstance3D { Mesh = new SphereMesh { Radius = .13f, Height = .26f }, MaterialOverride = Visuals.Material(new Color("ffcc83"), true), Position = new(0, 0, .5f) };
		_body.AddChild(casing); _body.AddChild(tip); _body.AddChild(flame);
		// Smoke trail: puffs left in the air behind the exhaust, warm at first, then grey, growing and fading.
		_smoke = new CpuParticles3D
		{
			Amount = 56, Lifetime = TrailLifetime, LocalCoords = false, Position = new(0, 0, .55f),
			Mesh = Effects.Puff(.34f), CastShadow = GeometryInstance3D.ShadowCastingSetting.Off,
			Direction = Vector3.Up, Spread = 180, InitialVelocityMin = .2f, InitialVelocityMax = .7f, Gravity = new(0, .8f, 0),
			AngleMin = 0, AngleMax = 360, ScaleAmountMin = .8f, ScaleAmountMax = 1.25f,
			ScaleAmountCurve = Effects.Grow(.35f, 1.5f),
			ColorRamp = Effects.Ramp((0, new Color(1, .85f, .55f, .9f)), (.15f, new Color(.92f, .92f, .9f, .8f)), (.6f, new Color(.7f, .72f, .74f, .5f)), (1, new Color(.55f, .57f, .6f, 0)))
		};
		AddChild(_smoke);
		_smoke.Emitting = true;
		_aim = AimPoint() ?? Position;
	}

	private Vector3? AimPoint() => Target != null && IsInstanceValid(Target) && Target.Alive
		? Target.VisualCenter + new Vector3(0, Target.IsBuilding ? 1.8f : Target.IsAircraft ? .5f : 1.1f, 0)
		: null;

	public override void _PhysicsProcess(double delta)
	{
		if (_exploded || Battle.Ended) return;
		float dt = (float)delta;
		_aim = AimPoint() ?? _aim;
		var toAim = _aim - Position;
		float step = Speed * dt;
		// Burst on the target's hull, not at its centre, so the explosion is not hidden inside the model.
		float hull = Target != null && IsInstanceValid(Target) && Target.Alive ? Target.Radius * .8f : 0;
		if (toAim.Length() <= step + hull) { Explode(toAim.Length() > hull ? _aim - toAim.Normalized() * hull : Position); return; }
		var direction = toAim.Normalized();
		Position += direction * step;
		if (Mathf.Abs(direction.Y) < .99f) LookAt(GlobalPosition + direction, Vector3.Up);
	}

	private void Explode(Vector3 at)
	{
		_exploded = true;
		Position = at;
		_body.Visible = false;
		// The puffs already in the air finish fading where they are; no new ones are made.
		_smoke.Emitting = false;
		Battle.MissileImpact(this);
		GetTree().CreateTimer(TrailLifetime + .1f, false).Timeout += QueueFree;
	}
}

// One-shot visual effects built in code: particle meshes, ramps and the missile's explosion.
public static class Effects
{
	// A square billboard particle whose colour comes from the colour ramp.
	public static QuadMesh Puff(float size) => new()
	{
		Size = new(size, size),
		Material = new StandardMaterial3D
		{
			Transparency = BaseMaterial3D.TransparencyEnum.Alpha, ShadingMode = BaseMaterial3D.ShadingModeEnum.Unshaded,
			VertexColorUseAsAlbedo = true, BillboardMode = BaseMaterial3D.BillboardModeEnum.Particles, CullMode = BaseMaterial3D.CullModeEnum.Disabled
		}
	};

	public static Curve Grow(float from, float to)
	{
		var curve = new Curve { MaxValue = Mathf.Max(1, to) };
		curve.AddPoint(new(0, from)); curve.AddPoint(new(1, to));
		return curve;
	}

	public static Gradient Ramp(params (float offset, Color color)[] stops)
	{
		var gradient = new Gradient
		{
			Offsets = System.Array.ConvertAll(stops, s => s.offset),
			Colors = System.Array.ConvertAll(stops, s => s.color)
		};
		return gradient;
	}

	// A burst that plays once and then frees itself.
	private static PixelImpact Burst(Node3D parent, Vector3 at, int amount, float lifetime, Mesh mesh, float speedMin, float speedMax, float spread, Vector3 gravity)
	{
		var burst = new PixelImpact
		{
			Amount = amount, Lifetime = lifetime, OneShot = true, Explosiveness = 1, Randomness = .3f, LocalCoords = false,
			Mesh = mesh, CastShadow = GeometryInstance3D.ShadowCastingSetting.Off, Position = at,
			Direction = Vector3.Up, Spread = spread, InitialVelocityMin = speedMin, InitialVelocityMax = speedMax, Gravity = gravity,
			DampingMin = 1, DampingMax = 2.5f, AngleMin = 0, AngleMax = 360
		};
		parent.AddChild(burst);
		return burst;
	}

	// Welding sparks: a small spray of white-hot sparks that fall and cool to orange.
	public static void WeldSparks(Node3D parent, Vector3 at)
	{
		var sparks = Burst(parent, at, 10, .45f, Puff(.07f), 2, 5, 70, new(0, -9, 0));
		sparks.ColorRamp = Ramp((0, new Color(1, 1, .9f)), (.4f, new Color(1, .8f, .4f)), (1, new Color(1, .45f, .1f, 0)));
	}

	// Missile explosion: flash, fireball, sparks, flying debris, rising smoke, a shockwave on the
	// ground and a scorch mark that fades away. Ground effects are skipped for hits high in the air.
	public static void MissileExplosion(Node3D parent, Vector3 at, int team)
	{
		Color accent = team == 0 ? Visuals.Cyan : Visuals.Red;

		var flash = new OmniLight3D { Position = at, LightColor = new Color("ffb45e"), LightEnergy = 7, OmniRange = 8, ShadowEnabled = false };
		parent.AddChild(flash);
		var fade = flash.CreateTween();
		fade.TweenProperty(flash, "light_energy", 0f, .3).SetEase(Tween.EaseType.Out);
		fade.TweenCallback(Callable.From(flash.QueueFree));

		var fireball = Burst(parent, at, 28, .6f, Puff(.8f), 1.2f, 3.6f, 180, new(0, 2, 0));
		fireball.ScaleAmountCurve = Grow(.6f, 2.2f);
		fireball.EmissionShape = CpuParticles3D.EmissionShapeEnum.Sphere; fireball.EmissionSphereRadius = .35f;
		fireball.ColorRamp = Ramp((0, new Color(1, 1, .85f)), (.2f, new Color(1, .78f, .3f)), (.55f, new Color(.95f, .35f, .08f, .85f)), (1, new Color(.3f, .1f, .05f, 0)));

		var sparks = Burst(parent, at, 30, .6f, Puff(.12f), 4, 10, 140, new(0, -9, 0));
		sparks.ColorRamp = Ramp((0, new Color(1, .95f, .7f)), (.5f, accent.Lerp(new Color(1, .6f, .2f), .5f)), (1, new Color(1, .4f, .1f, 0)));

		var debrisMesh = new BoxMesh { Size = new(.16f, .12f, .16f), Material = Visuals.Material(new Color("2b3236")) };
		var debris = Burst(parent, at, 12, 1.1f, debrisMesh, 4, 8.5f, 65, new(0, -20, 0));
		debris.ScaleAmountMin = .6f; debris.ScaleAmountMax = 1.4f;

		// Dark smoke that rises above the target and spreads, lingering after the fire is gone.
		var smoke = Burst(parent, at + new Vector3(0, .4f, 0), 24, 2.4f, Puff(.9f), .6f, 1.8f, 180, new(0, 1.8f, 0));
		smoke.Explosiveness = .8f;
		smoke.EmissionShape = CpuParticles3D.EmissionShapeEnum.Sphere; smoke.EmissionSphereRadius = .6f;
		smoke.ScaleAmountCurve = Grow(.6f, 3);
		smoke.ColorRamp = Ramp((0, new Color(.22f, .21f, .2f, 0)), (.1f, new Color(.2f, .19f, .18f, .85f)), (.55f, new Color(.32f, .32f, .33f, .6f)), (1, new Color(.45f, .46f, .48f, 0)));

		if (at.Y > 3) return;
		var ground = new Vector3(at.X, .06f, at.Z);

		var waveMaterial = new StandardMaterial3D { AlbedoColor = new Color(1, .8f, .5f, .7f), Transparency = BaseMaterial3D.TransparencyEnum.Alpha, ShadingMode = BaseMaterial3D.ShadingModeEnum.Unshaded, CullMode = BaseMaterial3D.CullModeEnum.Disabled };
		var wave = new MeshInstance3D { Mesh = new TorusMesh { InnerRadius = .9f, OuterRadius = 1, Rings = 40, RingSegments = 4 }, MaterialOverride = waveMaterial, Position = ground, Scale = new(.3f, .05f, .3f), CastShadow = GeometryInstance3D.ShadowCastingSetting.Off };
		parent.AddChild(wave);
		var expand = wave.CreateTween().SetParallel();
		expand.TweenProperty(wave, "scale", new Vector3(3.6f, .05f, 3.6f), .4).SetEase(Tween.EaseType.Out).SetTrans(Tween.TransitionType.Cubic);
		expand.TweenProperty(waveMaterial, "albedo_color:a", 0f, .4);
		expand.Chain().TweenCallback(Callable.From(wave.QueueFree));

		var scorchMaterial = new StandardMaterial3D { AlbedoColor = new Color(.08f, .07f, .06f, .6f), Transparency = BaseMaterial3D.TransparencyEnum.Alpha, ShadingMode = BaseMaterial3D.ShadingModeEnum.Unshaded };
		var scorch = new MeshInstance3D { Mesh = new CylinderMesh { TopRadius = 1.7f, BottomRadius = 1.7f, Height = .02f, RadialSegments = 10 }, MaterialOverride = scorchMaterial, Position = ground, RotationDegrees = new(0, (at.X * 37 + at.Z * 11) % 360, 0), CastShadow = GeometryInstance3D.ShadowCastingSetting.Off };
		parent.AddChild(scorch);
		var linger = scorch.CreateTween();
		linger.TweenInterval(3);
		linger.TweenProperty(scorchMaterial, "albedo_color:a", 0f, 2);
		linger.TweenCallback(Callable.From(scorch.QueueFree));
	}
}
