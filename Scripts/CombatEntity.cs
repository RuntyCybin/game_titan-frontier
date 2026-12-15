using Godot;

namespace Cybin;

public enum UnitKind { Humvee, Abrams, Artillery, Headquarters, Extractor, Puma, Leopard, Truck, PowerPlant, Airport, F35, F22, DefenseTower }

[Tool]
public partial class CombatEntity : Node3D
{
	public Battlefield Battle = null!;
	[Export] public UnitKind Kind { get; set; }
	[Export(PropertyHint.Enum, "Player,Enemy")] public int Team { get; set; }
	[ExportGroup("Combat")]
	[Export(PropertyHint.Range, "1,10000,1")] public float MaxHealth { get; set; } = 220;
	[Export(PropertyHint.Range, "0,30,0.1")] public float Speed { get; set; } = 5.5f;
	[Export(PropertyHint.Range, "0.1,60,0.1")] public float Range { get; set; } = 13;
	[Export(PropertyHint.Range, "0,1000,1")] public float Damage { get; set; } = 25;
	[Export(PropertyHint.Range, "0.05,10,0.05")] public float FireInterval { get; set; } = 1.1f;
	[Export(PropertyHint.Range, "0.1,10,0.05")] public float Radius { get; set; } = 1.25f;
	[ExportGroup("Editor Preview")]
	[Export] public bool PreviewAttackRange { get; set; }
	public float Health;
	public Vector3 Destination;
	public CombatEntity? Target;
	public bool Moving, Selected, AttackMove;
	// Column movement: the vehicle ahead in the queue, how far behind it to drive, and current travel direction.
	public CombatEntity? Follow;
	public float FollowGap;
	public Vector3 Heading = Vector3.Forward;
	// Truck construction: the building being made, its countdown, and whether it is waiting to be placed.
	public UnitKind? BuildKind;
	public float BuildRemaining;
	public bool BuildReady;
	// Headquarters rally: where new vehicles drive after rolling out, or the enemy they go to attack.
	public Vector3? Rally;
	public CombatEntity? RallyTarget;
	// Airport: fighters waiting to be built (paid up front) and the countdown of the first one.
	public readonly System.Collections.Generic.Queue<UnitKind> AirQueue = new();
	public float AirRemaining;
	// Fighter: the airport it belongs to and its parking spot there.
	public CombatEntity? Home;
	public Vector3 Pad;
	public const float FlightAltitude = 8;
	public bool IsBuilding => Kind == UnitKind.Headquarters || Kind == UnitKind.Extractor || Kind == UnitKind.PowerPlant || Kind == UnitKind.Airport || Kind == UnitKind.DefenseTower;
	public bool IsAircraft => Kind == UnitKind.F35 || Kind == UnitKind.F22;
	public bool Alive => Health > 0 && !IsQueuedForDeletion();
	public bool HomeAlive => Home != null && IsInstanceValid(Home) && Home.Alive;
	// Where the unit is drawn: aircraft fly above their ground position.
	public Vector3 VisualCenter => IsAircraft && _body != null ? Position + Vector3.Up * _body.Position.Y : Position;
	public string DisplayName => NameOf(Kind);
	public static string NameOf(UnitKind kind) => kind switch { UnitKind.Humvee => "HUMVEE", UnitKind.Abrams => "ABRAMS", UnitKind.Artillery => "ARTILLERÍA", UnitKind.Puma => "PUMA", UnitKind.Leopard => "LEOPARD", UnitKind.Truck => "TRUCK", UnitKind.Headquarters => "CENTRO DE MANDO", UnitKind.PowerPlant => "ESTACIÓN ELÉCTRICA", UnitKind.Airport => "AEROPUERTO", UnitKind.F35 => "F-35", UnitKind.F22 => "F-22", UnitKind.DefenseTower => "TORRE DEFENSORA", _ => "EXTRACTOR" };
	private MeshInstance3D _ring = null!;
	private MeshInstance3D? _rangeRing;
	private Node3D _body = null!;
	private Node3D? _turret;
	private float _cooldown;

	public override void _Ready()
	{
		_body = GetNode<Node3D>("Body");
		_ring = GetNode<MeshInstance3D>("SelectionRing");
		_rangeRing = GetNodeOrNull<MeshInstance3D>("AttackRange");
		_turret = GetNodeOrNull<Node3D>("Body/Turret");
		// Each instance owns its indicator resources: changing one unit cannot resize another.
		_ring.Mesh = (Mesh)_ring.Mesh.Duplicate();
		_ring.MaterialOverride = (Material)_ring.MaterialOverride.Duplicate();
		if (_rangeRing != null)
		{
			_rangeRing.Mesh = (Mesh)_rangeRing.Mesh.Duplicate();
			_rangeRing.MaterialOverride = (Material)_rangeRing.MaterialOverride.Duplicate();
		}
		Health = MaxHealth;
		Destination = Position;
		if (!Engine.IsEditorHint() && GetParent() is Battlefield battle) Battle = battle;
		UpdatePreview();
	}

	private int _previewTeam = -1;
	private float _previewRange = -1, _previewRadius = -1;

	public override void _Process(double delta)
	{
		if (Engine.IsEditorHint()) UpdatePreview();
	}

	private void UpdatePreview()
	{
		if (_ring == null) return;
		if (_previewRange != Range && _rangeRing?.Mesh is TorusMesh rangeMesh)
		{
			rangeMesh.OuterRadius = Mathf.Max(.1f, Range) + .045f;
			rangeMesh.InnerRadius = Mathf.Max(.1f, Range) - .045f;
			_previewRange = Range;
		}
		if (_previewRadius != Radius && _ring.Mesh is TorusMesh selectionMesh)
		{
			selectionMesh.OuterRadius = Radius + .405f;
			selectionMesh.InnerRadius = Radius + .295f;
			_previewRadius = Radius;
		}
		_ring.Visible = !Engine.IsEditorHint() && Selected;
		if (_rangeRing != null) _rangeRing.Visible = (!IsBuilding || Damage > 0) && (Engine.IsEditorHint() ? PreviewAttackRange : Selected);
		if (_previewTeam == Team) return;
		_previewTeam = Team;
		Color accent = Team == 0 ? Visuals.Cyan : Visuals.Red;
		Color armor = Team == 0 ? new Color("344b58") : new Color("65443f");
		foreach (Node child in _body.FindChildren("*", "MeshInstance3D", true, false))
		{
			if (child is not MeshInstance3D mesh || !mesh.HasMeta("team_role") || mesh.MaterialOverride is not StandardMaterial3D original) continue;
			var material = (StandardMaterial3D)original.Duplicate();
			string role = mesh.GetMeta("team_role").AsString();
			material.AlbedoColor = role switch { "accent" => accent, "turret" => armor.Lightened(.15f), "upper" => armor.Lightened(.12f), _ => armor };
			if (material.EmissionEnabled) material.Emission = material.AlbedoColor;
			mesh.MaterialOverride = material;
		}
		if (_ring.MaterialOverride is StandardMaterial3D ringMaterial)
		{
			ringMaterial.AlbedoColor = accent; ringMaterial.Emission = accent;
		}
		if (_rangeRing?.MaterialOverride is StandardMaterial3D rangeMaterial)
			rangeMaterial.AlbedoColor = new Color(accent, rangeMaterial.AlbedoColor.A);
	}
	public override void _PhysicsProcess(double delta)
	{
		if (Engine.IsEditorHint() || Battle == null || !Alive || Battle.Ended) return;
		float dt = (float)delta;
		_ring.Visible = Selected;
		if (_rangeRing != null) _rangeRing.Visible = Selected && Damage > 0;
		_cooldown -= dt;
		if (!IsBuilding) ResolveOverlaps(dt);
		if (Target != null && !Target.Alive)
		{
			Target = null;
			// Fighters head back to their parking spot once their target is destroyed.
			if (IsAircraft && HomeAlive) { Destination = Pad; Moving = true; AttackMove = false; Follow = null; }
		}
		if (IsAircraft) Fly(dt);
		if (Target == null && Damage > 0 && (!Moving || AttackMove || IsBuilding)) Target = Battle.NearestEnemy(this, Range);
		if (Target != null)
		{
			var difference = Target.Position - Position;
			if (difference.Length() <= Range + Target.Radius)
			{
				Face(Target.Position, dt);
				if (_cooldown <= 0 && Damage > 0)
				{
					_cooldown = FireInterval;
					Battle.Shoot(this, Target);
				}
				return;
			}
			if (!IsBuilding) MoveTowards(Target.Position, dt);
		}
		else if (Moving)
		{
			if (Position.DistanceTo(Destination) < .5f) { Moving = false; Follow = null; }
			else if (Follow != null && IsInstanceValid(Follow) && Follow.Alive && Follow.Moving)
			{
				// Drive in the leader's tracks, holding the gap; wait if already close behind it.
				var slot = Follow.Position - Follow.Heading * FollowGap;
				if (Position.DistanceTo(slot) > .6f && Position.DistanceTo(Follow.Position) > FollowGap * .9f) MoveTowards(slot, dt);
			}
			else MoveTowards(Destination, dt);
		}
	}

	// Parked on its airport spot a fighter sits on the apron facing the runway; otherwise it climbs to cruise altitude.
	private void Fly(float dt)
	{
		bool parked = HomeAlive && !Moving && Target == null && Position.DistanceTo(Pad) < 1;
		_body.Position = new(0, Mathf.MoveToward(_body.Position.Y, parked ? 0 : FlightAltitude, dt * 5), 0);
		if (parked) Face(Position + Vector3.Forward, dt);
	}

	private void Face(Vector3 point, float dt)
	{
		var dir = point - Position;
		// A building stays put; only its turret, if it has one, swings to the target.
		if (IsBuilding)
		{
			if (_turret != null) _turret.Rotation = new(0, Mathf.LerpAngle(_turret.Rotation.Y, Mathf.Atan2(-dir.X, -dir.Z), dt * 6), 0);
			return;
		}
		_body.Rotation = new(0, Mathf.LerpAngle(_body.Rotation.Y, Mathf.Atan2(-dir.X, -dir.Z), dt * 8), 0);
	}

	private void MoveTowards(Vector3 point, float dt)
	{
		Vector3 direction = (point - Position).Normalized();
		Vector3 separation = Vector3.Zero;
		foreach (var other in Battle.Entities)
		{
			if (other == this || !other.Alive || other.IsAircraft != IsAircraft) continue;
			Vector3 away = Position - other.Position;
			float distance = away.Length();
			float gap = Radius + other.Radius + .25f;
			if (distance < gap && distance > .01f) separation += away / distance * (gap - distance) * 2;
		}
		if (direction.LengthSquared() > .0001f) Heading = direction;
		var movement = direction + separation;
		if (movement.Length() > 1) movement = movement.Normalized();
		Position += movement * Speed * dt;
		float limit = Battle.MapSize / 2 - 3;
		Position = new(Mathf.Clamp(Position.X, -limit, limit), 0, Mathf.Clamp(Position.Z, -limit, limit));
		Face(point, dt);
	}

	// Hard collision: after steering, push apart any vehicles whose footprints still overlap.
	// Each unit corrects its own half against another unit; buildings never move, so the unit takes
	// the whole push, eased so a vehicle leaving the headquarters door slides out instead of jumping.
	private void ResolveOverlaps(float dt)
	{
		foreach (var other in Battle.Entities)
		{
			if (other == this || !other.Alive || other.IsAircraft != IsAircraft) continue;
			Vector3 away = Position - other.Position; away.Y = 0;
			float distance = away.Length(), gap = Radius + other.Radius;
			if (distance >= gap) continue;
			if (distance < .001f) { away = new Vector3(Mathf.Cos(GetInstanceId() % 628 / 100f), 0, Mathf.Sin(GetInstanceId() % 628 / 100f)); distance = 1; }
			float push = gap - distance;
			push = other.IsBuilding ? Mathf.Min(push, 6 * dt) : push * .5f;
			Position += away / distance * push;
		}
		float limit = Battle.MapSize / 2 - 3;
		Position = new(Mathf.Clamp(Position.X, -limit, limit), 0, Mathf.Clamp(Position.Z, -limit, limit));
	}

	public void TakeDamage(float amount)
	{
		if (!Alive) return;
		Health = Mathf.Max(0, Health - amount);
		if (Health <= 0) Battle.DestroyEntity(this);
	}
}
