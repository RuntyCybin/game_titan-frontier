using Godot;

namespace Cybin;

// Target lock on the enemy that was clicked: four arrowheads slam in from outside while turning a
// quarter of a turn and lock onto a bright ring that snaps tight around the target. On the lock, a
// shockwave rings outwards and the ground under the target flashes red; then it all fades out.
// A repeated click restarts the same reticle instead of stacking several.
public partial class AttackClick : Node3D
{
    [Export(PropertyHint.Range, "0.2,2,0.05")] public float Duration { get; set; } = .9f;
    // Share of the animation spent closing in; the lock happens at its end.
    private const float Lock = .28f;
    private static readonly Color Red = new(1, .25f, .18f);
    private StandardMaterial3D _ringMaterial = null!, _arrowMaterial = null!, _waveMaterial = null!, _flashMaterial = null!;
    private MeshInstance3D _ring = null!, _wave = null!, _flash = null!;
    private Node3D _arrows = null!;
    private readonly Node3D[] _heads = new Node3D[4];
    private float _radius = 1, _time = -1;

    private static StandardMaterial3D Glow(Color color) => new()
    {
        AlbedoColor = color, Transparency = BaseMaterial3D.TransparencyEnum.Alpha, ShadingMode = BaseMaterial3D.ShadingModeEnum.Unshaded,
        CullMode = BaseMaterial3D.CullModeEnum.Disabled
    };

    private MeshInstance3D Add(Node3D parent, Mesh mesh, StandardMaterial3D material, Vector3 position = default, Vector3 rotation = default)
    {
        var part = new MeshInstance3D { Mesh = mesh, MaterialOverride = material, Position = position, RotationDegrees = rotation, CastShadow = GeometryInstance3D.ShadowCastingSetting.Off };
        parent.AddChild(part);
        return part;
    }

    public override void _Ready()
    {
        _ringMaterial = Glow(Red); _arrowMaterial = Glow(Red.Lightened(.2f));
        _waveMaterial = Glow(Red); _flashMaterial = Glow(new Color(Red, 0));
        _flash = Add(this, new CylinderMesh { TopRadius = 1, BottomRadius = 1, Height = .01f, RadialSegments = 32 }, _flashMaterial, new(0, -.04f, 0));
        _ring = Add(this, new TorusMesh { InnerRadius = .86f, OuterRadius = 1, Rings = 64, RingSegments = 4 }, _ringMaterial);
        _wave = Add(this, new TorusMesh { InnerRadius = .95f, OuterRadius = 1, Rings = 64, RingSegments = 4 }, _waveMaterial);
        _arrows = new Node3D();
        AddChild(_arrows);
        var arm = new BoxMesh { Size = new(.8f, .03f, .2f) };
        for (int i = 0; i < 4; i++)
        {
            // An arrowhead is a flat "V" whose tip points at the target (-Z of its pivot).
            var pivot = new Node3D { RotationDegrees = new(0, i * 90, 0) };
            _arrows.AddChild(pivot);
            var head = new Node3D();
            pivot.AddChild(head);
            foreach (float side in new[] { 1f, -1f })
                Add(head, arm, _arrowMaterial, new(side * .31f, 0, .26f), new(0, -40 * side, 0));
            _heads[i] = head;
        }
        Visible = _time >= 0;
    }

    public void Play(float targetRadius)
    {
        _radius = targetRadius + .65f;
        _time = 0;
        Visible = true;
        Update();
    }

    public override void _Process(double delta)
    {
        if (_time < 0) return;
        _time += (float)delta;
        if (_time >= Duration) { QueueFree(); return; }
        Update();
    }

    private void Update()
    {
        float t = Mathf.Clamp(_time / Duration, 0, 1);
        float closing = Mathf.Min(1, t / Lock), after = Mathf.Max(0, (t - Lock) / (1 - Lock));
        float ease = 1 - Mathf.Pow(1 - closing, 3);
        // Fades out over the last 40 %.
        float fade = t < .6f ? 1 : 1 - (t - .6f) / .4f;

        // Ring: snaps in from wide with a small overshoot, then breathes once.
        float overshoot = closing < 1 ? Mathf.Lerp(1.7f, .92f, ease) : Mathf.Lerp(.92f, 1, Mathf.Min(1, after * 4));
        float ringScale = _radius * overshoot * (1 + .04f * Mathf.Sin(after * Mathf.Pi * 2));
        _ring.Scale = new(ringScale, .12f, ringScale);
        _ringMaterial.AlbedoColor = new Color(Red.Lightened(closing < 1 ? 0 : .35f * (1 - Mathf.Min(1, after * 3))), fade);

        // Arrowheads: from far out to just outside the ring, turning 45 degrees into place.
        float reach = Mathf.Lerp(_radius * 2.3f, _radius + .4f, ease);
        foreach (var head in _heads) { head.Position = new(0, 0, reach); head.Scale = Vector3.One * Mathf.Lerp(1.8f, 1.35f, ease); }
        _arrows.RotationDegrees = new(0, Mathf.Lerp(45, 0, ease), 0);
        _arrowMaterial.AlbedoColor = new Color(_arrowMaterial.AlbedoColor, fade);

        // On the lock: a shockwave runs outwards and the ground flashes.
        _wave.Visible = closing >= 1 && after < .5f;
        float wave = _radius * Mathf.Lerp(1, 2.1f, Mathf.Min(1, after * 2));
        _wave.Scale = new(wave, .08f, wave);
        _waveMaterial.AlbedoColor = new Color(Red, .9f * (1 - Mathf.Min(1, after * 2)));
        _flash.Scale = new(_radius * .95f, 1, _radius * .95f);
        float flash = closing < 1 ? .15f * closing : .45f * Mathf.Max(0, 1 - after * 2.5f);
        _flashMaterial.AlbedoColor = new Color(Red, flash);
    }
}
