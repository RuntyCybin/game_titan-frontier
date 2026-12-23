using Godot;

namespace Cybin;

public enum UnitKind { Humvee, Abrams, Artillery, Headquarters, Extractor, Puma, Leopard, Truck, PowerPlant, Airport, F35, F22, DefenseTower, MissileTower, Workshop }

// Extra weapon a ground vehicle can have fitted on a workshop platform (one per vehicle).
public enum VehicleUpgrade { None, MachineGun, MissileLauncher }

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
	// Truck: how far from itself it can place a building (0 for units that do not build).
	[Export(PropertyHint.Range, "0,60,0.1")] public float BuildRange { get; set; }
	// Fighters: missiles carried when full (0 for units with unlimited fire). Reloaded on the airport pad.
	[Export(PropertyHint.Range, "0,20,1")] public int MissileCapacity { get; set; }
	public int Missiles;
	public const float RearmTime = 1.5f;
	private float _rearm;
	public bool OutOfMissiles => MissileCapacity > 0 && Missiles == 0;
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
	// Workshop upgrade: an extra turret on the roof that fires on its own at the nearest enemy in its
	// reach, even while the vehicle drives, alongside the vehicle's own weapon.
	public VehicleUpgrade Upgrade { get; private set; }
	private Node3D? _mount;
	private CombatEntity? _upgradeTarget;
	private float _upgradeCooldown;
	public static string UpgradeName(VehicleUpgrade upgrade) => upgrade == VehicleUpgrade.MachineGun ? "TORRETA METRALLETA" : "TORRETA DE MISILES";
	// Machine gun: light, fast bursts. Missile turret: one guided missile of two Abrams shots every 4 s.
	public static float UpgradeDamage(VehicleUpgrade upgrade) => upgrade == VehicleUpgrade.MachineGun ? 6 : 50;
	public static float UpgradeInterval(VehicleUpgrade upgrade) => upgrade == VehicleUpgrade.MachineGun ? .3f : 4;
	public static float UpgradeRange(VehicleUpgrade upgrade) => upgrade == VehicleUpgrade.MachineGun ? 10 : 14;
	// Where the upgrade's shots and missiles leave from: the front of the roof turret.
	public Vector3 UpgradeMuzzle => _mount == null ? VisualCenter + Vector3.Up * 1.5f
		: _mount.GlobalPosition + Vector3.Up * (Upgrade == VehicleUpgrade.MachineGun ? .14f : .45f) - _mount.GlobalBasis.Z.Normalized() * .8f;
	public bool IsBuilding => Kind == UnitKind.Headquarters || Kind == UnitKind.Extractor || Kind == UnitKind.PowerPlant || Kind == UnitKind.Airport || Kind == UnitKind.DefenseTower || Kind == UnitKind.MissileTower || Kind == UnitKind.Workshop;
	public bool IsAircraft => Kind == UnitKind.F35 || Kind == UnitKind.F22;
	public bool Alive => Health > 0 && !IsQueuedForDeletion();
	public bool HomeAlive => Home != null && IsInstanceValid(Home) && Home.Alive;
	// Where the unit is drawn: aircraft fly above their ground position.
	public Vector3 VisualCenter => IsAircraft && _body != null ? Position + Vector3.Up * _body.Position.Y : Position;
	public string DisplayName => NameOf(Kind);
	public static string NameOf(UnitKind kind) => kind switch { UnitKind.Humvee => "HUMVEE", UnitKind.Abrams => "ABRAMS", UnitKind.Artillery => "ARTILLERÍA", UnitKind.Puma => "PUMA", UnitKind.Leopard => "LEOPARD", UnitKind.Truck => "TRUCK", UnitKind.Headquarters => "CENTRO DE MANDO", UnitKind.PowerPlant => "ESTACIÓN ELÉCTRICA", UnitKind.Airport => "AEROPUERTO", UnitKind.F35 => "F-35", UnitKind.F22 => "F-22", UnitKind.DefenseTower => "TORRE DEFENSORA", UnitKind.MissileTower => "TORRE DE MISILES", UnitKind.Workshop => "TALLER", _ => "EXTRACTOR" };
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
		Missiles = MissileCapacity;
		Destination = Position;
		if (!Engine.IsEditorHint() && GetParent() is Battlefield battle) Battle = battle;
		UpdatePreview();
	}

	private int _previewTeam = -1;
	private float _previewRange = -1, _previewRadius = -1;
	// The range circle shows how far the unit shoots or, for a builder that does not shoot, how far it builds.
	private float RingRange => Damage > 0 ? Range : BuildRange;
	private bool HasRangeRing => Damage > 0 || BuildRange > 0;

	public override void _Process(double delta)
	{
		if (Engine.IsEditorHint()) UpdatePreview();
	}

	private void UpdatePreview()
	{
		if (_ring == null) return;
		if (_previewRange != RingRange && _rangeRing?.Mesh is TorusMesh rangeMesh)
		{
			rangeMesh.OuterRadius = Mathf.Max(.1f, RingRange) + .045f;
			rangeMesh.InnerRadius = Mathf.Max(.1f, RingRange) - .045f;
			_previewRange = RingRange;
		}
		if (_previewRadius != Radius && _ring.Mesh is TorusMesh selectionMesh)
		{
			selectionMesh.OuterRadius = Radius + .405f;
			selectionMesh.InnerRadius = Radius + .295f;
			_previewRadius = Radius;
		}
		_ring.Visible = !Engine.IsEditorHint() && Selected;
		if (_rangeRing != null) _rangeRing.Visible = HasRangeRing && (Engine.IsEditorHint() ? PreviewAttackRange : Selected);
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
		if (_rangeRing != null) _rangeRing.Visible = HasRangeRing && (Selected || Battle.PlaceTruck == this);
		_cooldown -= dt;
		if (!IsBuilding) ResolveOverlaps(dt);
		Recoil(dt);
		if (Target != null && !Target.Alive)
		{
			Target = null;
			// Fighters head back to their parking spot once their target is destroyed.
			if (IsAircraft && HomeAlive) { Destination = Pad; Moving = true; AttackMove = false; Follow = null; }
		}
		if (IsAircraft) Fly(dt);
		if (Upgrade != VehicleUpgrade.None) FireUpgrade(dt);
		// A fighter with no missiles left drops its target and cannot pick another until it rearms.
		if (OutOfMissiles && Target != null) { Target = null; ReturnToRearm(); }
		if (Target == null && Damage > 0 && !OutOfMissiles && (!Moving || AttackMove || IsBuilding)) Target = Battle.NearestEnemy(this, Range);
		if (Target != null)
		{
			var difference = Target.Position - Position;
			if (difference.Length() <= Range + Target.Radius)
			{
				Face(Target.Position, dt);
				if (_cooldown <= 0 && Damage > 0) Fire(Target);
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
	// Landed on its pad, it is rearmed one missile every RearmTime seconds.
	private void Fly(float dt)
	{
		bool parked = HomeAlive && !Moving && Target == null && Position.DistanceTo(Pad) < 1;
		_body.Position = new(0, Mathf.MoveToward(_body.Position.Y, parked ? 0 : FlightAltitude, dt * 5), 0);
		if (parked) Face(Position + Vector3.Forward, dt);
		bool landed = parked && _body.Position.Y < .05f;
		if (!landed || Missiles >= MissileCapacity) { _rearm = 0; return; }
		_rearm += dt;
		if (_rearm >= RearmTime) { _rearm = 0; Missiles++; }
	}

	// One shot (or missile) at the target. A fighter that has just fired its last missile flies home.
	public void Fire(CombatEntity target)
	{
		_cooldown = FireInterval;
		if (RecoilAngle > 0) _recoil = 0;
		if (MissileCapacity > 0) Missiles--;
		Battle.Shoot(this, target);
		if (OutOfMissiles) { Target = null; ReturnToRearm(); }
	}

	// The roof turret keeps the vehicle's target while it is in reach, otherwise takes the nearest enemy,
	// swings round to it and fires; with nothing to shoot it turns back to face forward.
	private void FireUpgrade(float dt)
	{
		_upgradeCooldown -= dt;
		float range = UpgradeRange(Upgrade);
		bool InReach(CombatEntity? enemy) => enemy != null && IsInstanceValid(enemy) && enemy.Alive && enemy.Team != Team && enemy.Position.DistanceTo(Position) <= range + enemy.Radius;
		if (!InReach(_upgradeTarget)) _upgradeTarget = InReach(Target) ? Target : Battle.NearestEnemy(this, range);
		float aim = 0;
		if (_upgradeTarget != null)
		{
			var dir = _upgradeTarget.Position - Position;
			aim = Mathf.Atan2(-dir.X, -dir.Z) - _body.Rotation.Y;
		}
		if (_mount != null) _mount.Rotation = new(0, Mathf.LerpAngle(_mount.Rotation.Y, aim, dt * 10), 0);
		if (_upgradeTarget == null || _upgradeCooldown > 0) return;
		_upgradeCooldown = UpgradeInterval(Upgrade);
		Battle.FireUpgrade(this, _upgradeTarget);
	}

	// Fits the workshop upgrade: the turret model goes on the highest point of the roof.
	public void InstallUpgrade(VehicleUpgrade upgrade)
	{
		if (upgrade == VehicleUpgrade.None || Upgrade != VehicleUpgrade.None) return;
		Upgrade = upgrade;
		_upgradeCooldown = 0;
		var toBody = _body.GlobalTransform.AffineInverse();
		var boxes = new System.Collections.Generic.List<Aabb>();
		Aabb? bounds = null;
		foreach (Node child in _body.FindChildren("*", "MeshInstance3D", true, false))
			if (child is MeshInstance3D { Mesh: not null } mesh)
			{
				var box = toBody * mesh.GlobalTransform * mesh.GetAabb();
				boxes.Add(box);
				bounds = bounds?.Merge(box) ?? box;
			}
		var whole = bounds ?? new Aabb(Vector3.Zero, new Vector3(1, 2, 1));
		// The roof is the top of the broad parts: antennas, barrels and other thin pieces do not count.
		float footprint = whole.Size.X * whole.Size.Z, roof = 0;
		foreach (var box in boxes)
			if (box.Size.X * box.Size.Z >= footprint * .12f) roof = Mathf.Max(roof, box.End.Y);
		var top = new Aabb(whole.Position, new Vector3(whole.Size.X, (roof > 0 ? roof : whole.End.Y) - whole.Position.Y, whole.Size.Z));
		// Built at real size whatever the scale of the vehicle model.
		var scale = _body.Scale;
		_mount = new Node3D { Name = "Upgrade", Position = new(0, top.End.Y, top.GetCenter().Z), Scale = new(1 / scale.X, 1 / scale.Y, 1 / scale.Z) };
		_body.AddChild(_mount);
		Color accent = Team == 0 ? Visuals.Cyan : Visuals.Red;
		Color armor = Team == 0 ? new Color("344b58") : new Color("65443f");
		MeshInstance3D Part(Mesh mesh, Vector3 position, Color color, bool glow = false, Vector3? rotation = null)
		{
			var part = new MeshInstance3D { Mesh = mesh, Position = position, MaterialOverride = Visuals.Material(color, glow), RotationDegrees = rotation ?? Vector3.Zero };
			_mount.AddChild(part);
			return part;
		}
		var dark = new Color("1a2228");
		if (upgrade == VehicleUpgrade.MachineGun)
		{
			Part(new CylinderMesh { TopRadius = .3f, BottomRadius = .34f, Height = .12f, RadialSegments = 10 }, new(0, .06f, 0), armor);
			Part(new BoxMesh { Size = new(.5f, .26f, .55f) }, new(0, .25f, .05f), armor.Lightened(.15f));
			Part(new BoxMesh { Size = new(.18f, .2f, .3f) }, new(.34f, .24f, .1f), armor);
			Part(new CylinderMesh { TopRadius = .04f, BottomRadius = .05f, Height = .9f, RadialSegments = 8 }, new(0, .28f, -.62f), dark, false, new(-90, 0, 0));
			Part(new CylinderMesh { TopRadius = .065f, BottomRadius = .065f, Height = .14f, RadialSegments = 8 }, new(0, .28f, -1.04f), dark, false, new(-90, 0, 0));
			Part(new BoxMesh { Size = new(.52f, .04f, .12f) }, new(0, .39f, -.12f), accent, true);
		}
		else
		{
			Part(new CylinderMesh { TopRadius = .34f, BottomRadius = .38f, Height = .14f, RadialSegments = 10 }, new(0, .07f, 0), armor);
			Part(new BoxMesh { Size = new(.26f, .3f, .3f) }, new(0, .28f, 0), armor);
			Part(new BoxMesh { Size = new(.9f, .46f, .8f) }, new(0, .6f, .05f), armor.Lightened(.15f), false, new(8, 0, 0));
			// Four tubes in a 2 x 2 block, their caps lit in the team colour.
			for (int i = 0; i < 4; i++)
				Part(new CylinderMesh { TopRadius = .09f, BottomRadius = .09f, Height = .06f, RadialSegments = 8 }, new(i % 2 == 0 ? -.21f : .21f, i < 2 ? .5f : .72f, -.37f), accent, true, new(-82, 0, 0));
			Part(new BoxMesh { Size = new(.92f, .05f, .1f) }, new(0, .86f, .3f), accent, true, new(8, 0, 0));
		}
	}

	private void ReturnToRearm()
	{
		if (!IsAircraft || !HomeAlive) return;
		Destination = Pad; Moving = true; AttackMove = false; Follow = null;
	}

	// Recoil: a tank's cannon shot rocks the whole vehicle back onto its rear axle (the nose lifts),
	// then it settles forward again with a small swing past level before coming to rest.
	public const float RecoilTime = .6f;
	private float RecoilAngle => Kind switch { UnitKind.Abrams => 4, UnitKind.Leopard => 4.5f, _ => 0 };
	private float _recoil = -1, _pitch;

	private void Recoil(float dt)
	{
		if (_recoil < 0) return;
		_recoil += dt;
		float t = _recoil, kick = .06f, angle = Mathf.DegToRad(RecoilAngle);
		if (t >= RecoilTime) { _recoil = -1; _pitch = 0; }
		else _pitch = t < kick ? angle * t / kick : angle * Mathf.Exp(-(t - kick) * 7) * Mathf.Cos((t - kick) * 13);
		_body.Rotation = new(_pitch, _body.Rotation.Y, 0);
		// Pivot on the rear axle while the nose is up, on the front axle on the swing forward: the body is
		// shifted so that axle stays on the ground while it tilts.
		float axle = Radius * .75f * (_pitch >= 0 ? 1 : -1);
		_body.Position = new Basis(Vector3.Up, _body.Rotation.Y) * new Vector3(0, Mathf.Sin(_pitch) * axle, axle * (1 - Mathf.Cos(_pitch)));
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
		_body.Rotation = new(_pitch, Mathf.LerpAngle(_body.Rotation.Y, Mathf.Atan2(-dir.X, -dir.Z), dt * 8), 0);
	}

	// Route around trees and rocks: waypoints to the goal it was planned for, and how long ago.
	private System.Collections.Generic.List<Vector3>? _path;
	private Vector3 _pathGoal;
	private bool _pathPlanned;
	private float _pathAge;
	private int _pathIndex;
	private const float ReplanDistance = 3, ReplanTime = 2.5f;

	// Where to drive now to reach a point: straight at it when the way is clear, otherwise the next
	// waypoint of a route around the obstacles (planned again when the goal moves or it gets old).
	private Vector3 NextStep(Vector3 point, float dt)
	{
		var nav = Battle.Nav;
		_pathAge += dt;
		if (nav == null || nav.Clear(Position, point)) { _path = null; _pathPlanned = false; return point; }
		bool stale = !_pathPlanned || _pathGoal.DistanceTo(point) > ReplanDistance || _pathAge > ReplanTime;
		if (stale && Battle.TakePathSearch())
		{
			_path = nav.FindPath(Position, point);
			_pathGoal = point; _pathPlanned = true; _pathAge = 0; _pathIndex = 0;
		}
		if (_path == null) return point;
		while (_pathIndex < _path.Count - 1 && (Position.DistanceTo(_path[_pathIndex]) < 1.2f || nav.Clear(Position, _path[_pathIndex + 1]))) _pathIndex++;
		// The route ends at the goal it was planned for; once there, head for the goal as it is now.
		return _pathIndex == _path.Count - 1 && Position.DistanceTo(_path[_pathIndex]) < 1.2f ? point : _path[_pathIndex];
	}

	private void MoveTowards(Vector3 point, float dt)
	{
		if (!IsAircraft) point = NextStep(point, dt);
		Vector3 direction = (point - Position).Normalized();
		Vector3 separation = Vector3.Zero;
		foreach (var other in Battle.Entities)
		{
			// A workshop platform is driven onto, not around.
			if (other == this || !other.Alive || other.IsAircraft != IsAircraft || other.Kind == UnitKind.Workshop) continue;
			Vector3 away = Position - other.Position;
			float distance = away.Length();
			float gap = Radius + other.Radius + .25f;
			if (distance < gap && distance > .01f) separation += away / distance * (gap - distance) * 2;
		}
		if (direction.LengthSquared() > .0001f) Heading = direction;
		var movement = direction + separation + (IsAircraft ? Vector3.Zero : AvoidObstacles(direction, point));
		if (movement.Length() > 1) movement = movement.Normalized();
		Position += movement * Speed * dt;
		float limit = Battle.MapSize / 2 - 3;
		Position = new(Mathf.Clamp(Position.X, -limit, limit), 0, Mathf.Clamp(Position.Z, -limit, limit));
		if (!IsAircraft) PushOutOfObstacles();
		Face(Position + (movement.LengthSquared() > .0001f ? movement : direction), dt);
	}

	// Steering around trees and rocks: a vehicle about to run into one veers to the side it is already
	// closer to, harder the nearer and more head-on the obstacle is.
	private const float AvoidLookAhead = 3.5f;
	private Vector3 AvoidObstacles(Vector3 direction, Vector3 point)
	{
		if (direction.LengthSquared() < .0001f) return Vector3.Zero;
		Vector3 avoidance = Vector3.Zero, right = direction.Cross(Vector3.Up);
		float toPoint = Position.DistanceTo(point);
		foreach (var obstacle in Battle.ObstaclesNear(Position, Radius + AvoidLookAhead + 4))
		{
			var to = obstacle.Center - Position;
			float ahead = to.Dot(direction), clear = Radius + obstacle.Radius + .4f;
			if (ahead <= 0 || ahead - obstacle.Radius > Mathf.Min(toPoint, AvoidLookAhead + Radius)) continue;
			float side = to.Dot(right);
			if (Mathf.Abs(side) >= clear) continue;
			// Head-on: always pass on the same side (per vehicle) instead of dithering between the two.
			float sign = Mathf.Abs(side) < .05f ? (GetInstanceId() % 2 == 0 ? 1 : -1) : -Mathf.Sign(side);
			float closeness = 1 - Mathf.Clamp((ahead - clear) / AvoidLookAhead, 0, 1);
			avoidance += right * sign * (1 - Mathf.Abs(side) / clear) * (.6f + closeness) * 1.6f;
		}
		return avoidance;
	}

	// Trees and rocks never move: a vehicle overlapping one is put back just outside it.
	private void PushOutOfObstacles()
	{
		foreach (var obstacle in Battle.ObstaclesNear(Position, Radius + 4))
		{
			var away = Position - obstacle.Center; away.Y = 0;
			float distance = away.Length(), gap = Radius + obstacle.Radius;
			if (distance >= gap) continue;
			if (distance < .001f) { away = Vector3.Right; distance = 1; }
			Position += away / distance * (gap - distance);
		}
	}

	// Hard collision: after steering, push apart any vehicles whose footprints still overlap.
	// Each unit corrects its own half against another unit; buildings never move, so the unit takes
	// the whole push, eased so a vehicle leaving the headquarters door slides out instead of jumping.
	private void ResolveOverlaps(float dt)
	{
		foreach (var other in Battle.Entities)
		{
			// A workshop platform is driven onto, not around.
			if (other == this || !other.Alive || other.IsAircraft != IsAircraft || other.Kind == UnitKind.Workshop) continue;
			Vector3 away = Position - other.Position; away.Y = 0;
			float distance = away.Length(), gap = Radius + other.Radius;
			if (distance >= gap) continue;
			if (distance < .001f) { away = new Vector3(Mathf.Cos(GetInstanceId() % 628 / 100f), 0, Mathf.Sin(GetInstanceId() % 628 / 100f)); distance = 1; }
			float push = gap - distance;
			push = other.IsBuilding ? Mathf.Min(push, 6 * dt) : push * .5f;
			Position += away / distance * push;
		}
		if (!IsAircraft) PushOutOfObstacles();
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
