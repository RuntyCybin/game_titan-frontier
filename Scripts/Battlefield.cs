using Godot;
using System;
using System.Collections.Generic;
using System.Linq;

namespace Cybin;

public partial class Battlefield : Node3D
{
	[Export] public string MapTitle { get; set; } = "FRONTERA DE TITANIO";
	[Export] public string ObjectiveText { get; set; } = "Destruye el mando enemigo al noreste.";
	public readonly List<CombatEntity> Entities = new();
	public readonly List<CombatEntity> Selection = new();
	public readonly List<Vector3> Deposits = new();
	public readonly Queue<UnitKind> Production = new();
	public Camera3D Camera = null!;
	public CombatEntity PlayerBase = null!, EnemyBase = null!;
	public BattleHud Hud = null!;
	public const int DepositTotal = 100000, BaseIncome = 20, ExtractorRate = 60, ExtractorCost = 1000, HeadquartersCost = 5000, PowerPlantCost = 800, AirportCost = 3000, AirportCapacity = 5, DefenseTowerCost = 1200, MissileTowerCost = 2000, WorkshopCost = 1500, MachineGunCost = 600, MissileLauncherCost = 1200;
	// Range in DefenseTower.tscn; used to draw the range while placing a tower.
	public const float DefenseTowerRange = 13;
	// Missile tower reach (Range in MissileTower.tscn): longer than the gun tower, which it backs up.
	public const float MissileTowerRange = 18;
	public int Credits = 4000, Wave;
	public float[] DepositReserve = System.Array.Empty<float>();
	public float NextWave = 55, ProductionRemaining;
	public bool Ended, Won, BuildMode, AttackOrder;
	// Truck currently placing its finished building (BuildMode is the placement cursor).
	public CombatEntity? PlaceTruck;
	public string Status = "Selecciona tus vehículos y asegura los depósitos de titanio.";
	public Vector2 DragStart, DragEnd;
	public bool Dragging;
	public bool Paused => GetTree().Paused;
	// Vehicle production is offered only while one of the player's headquarters is selected.
	public bool HeadquartersSelected => Selection.Any(e => e.Team == 0 && e.Kind == UnitKind.Headquarters && e.Alive);
	public CombatEntity? SelectedAirport => Selection.FirstOrDefault(e => e.Team == 0 && e.Kind == UnitKind.Airport && e.Alive);
	private Node3D _cameraRig = null!;
	private bool _rotating;
	// Camera tilt: its height angle over the ground, from MinElevation (low, towards the horizon) to
	// MaxElevation (straight down), and its distance from the point it looks at.
	public const float MinElevation = 20, MaxElevation = 90, TiltKeySpeed = 45;
	public float Elevation { get; private set; }
	private float _cameraDistance;
	private float _zoom = 50, _incomeTime;
	private readonly RandomNumberGenerator _rng = new();
	private readonly Dictionary<int, List<CombatEntity>> _groups = new();
	private MeshInstance3D _buildPreview = null!, _rallyMarker = null!;
	private bool _smokeTest;
	private int _smokeFrames;
	private int _previewFrames;
	private PackedScene? _pixelImpactScene;

	public override void _Ready()
	{
		_rng.Seed = 26092026;
		_cameraRig = GetNode<Node3D>("CameraRig");
		Camera = _cameraRig.GetNode<Camera3D>("Camera3D");
		_zoom = Camera.Size;
		_cameraDistance = Camera.Position.Length();
		SetElevation(Mathf.RadToDeg(Mathf.Atan2(Camera.Position.Y, Camera.Position.Z)));
		foreach (var entity in GetChildren().OfType<CombatEntity>())
		{
			entity.Battle = this;
			Entities.Add(entity);
		}
		PlayerBase = Entities.Single(e => e.Kind == UnitKind.Headquarters && e.Team == 0);
		EnemyBase = Entities.Single(e => e.Kind == UnitKind.Headquarters && e.Team == 1);
		foreach (var deposit in GetNode<Node3D>("Map/Deposits").GetChildren().OfType<Node3D>())
			Deposits.Add(ToLocal(deposit.GlobalPosition));
		DepositReserve = Deposits.Select(_ => (float)DepositTotal).ToArray();
		CollectObstacles(GetNode<Node3D>("Map"));
		Nav = new NavGrid(MapSize, MapSize / 2 - 3, Obstacles);
		_buildPreview = Visuals.Ring(this, 2.8f, Visuals.Cyan); _buildPreview.Visible = false;
		_rallyMarker = Visuals.Ring(this, 1.4f, Visuals.Cyan); _rallyMarker.Visible = false;
		var canvas = new CanvasLayer(); AddChild(canvas);
		Hud = new BattleHud { Battle = this }; canvas.AddChild(Hud);
		_smokeTest = OS.GetCmdlineUserArgs().Contains("--smoke-test");
		if (_smokeTest) RunSmokeChecks();
	}

	[Export] public float MapSize { get; set; } = 120;

	[ExportGroup("Production Scenes")]
	[Export] public PackedScene HumveeScene { get; set; } = null!;
	[Export] public PackedScene AbramsScene { get; set; } = null!;
	[Export] public PackedScene PumaScene { get; set; } = null!;
	[Export] public PackedScene TruckScene { get; set; } = null!;
	[Export] public PackedScene LeopardScene { get; set; } = null!;
	[Export] public PackedScene ArtilleryScene { get; set; } = null!;
	[Export] public PackedScene HeadquartersScene { get; set; } = null!;
	[Export] public PackedScene ExtractorScene { get; set; } = null!;
	[Export] public PackedScene PowerPlantScene { get; set; } = GD.Load<PackedScene>("res://Scenes/Buildings/PowerPlant.tscn");
	[Export] public PackedScene AirportScene { get; set; } = GD.Load<PackedScene>("res://Scenes/Buildings/Airport.tscn");
	[Export] public PackedScene DefenseTowerScene { get; set; } = GD.Load<PackedScene>("res://Scenes/Buildings/DefenseTower.tscn");
	[Export] public PackedScene MissileTowerScene { get; set; } = GD.Load<PackedScene>("res://Scenes/Buildings/MissileTower.tscn");
	[Export] public PackedScene WorkshopScene { get; set; } = GD.Load<PackedScene>("res://Scenes/Buildings/Workshop.tscn");
	[Export] public PackedScene F35Scene { get; set; } = GD.Load<PackedScene>("res://Scenes/Units/F35.tscn");
	[Export] public PackedScene F22Scene { get; set; } = GD.Load<PackedScene>("res://Scenes/Units/F22.tscn");

	public PackedScene SceneFor(UnitKind kind) => kind switch
	{
		UnitKind.Humvee => HumveeScene, UnitKind.Abrams => AbramsScene,
		UnitKind.Artillery => ArtilleryScene, UnitKind.Puma => PumaScene, UnitKind.Leopard => LeopardScene, UnitKind.Truck => TruckScene, UnitKind.Headquarters => HeadquartersScene, UnitKind.PowerPlant => PowerPlantScene,
		UnitKind.Airport => AirportScene, UnitKind.F35 => F35Scene, UnitKind.F22 => F22Scene, UnitKind.DefenseTower => DefenseTowerScene, UnitKind.MissileTower => MissileTowerScene, UnitKind.Workshop => WorkshopScene,
		_ => ExtractorScene
	};

	public CombatEntity Spawn(UnitKind kind, int team, Vector3 position)
	{
		var entity = SceneFor(kind).Instantiate<CombatEntity>();
		entity.Battle = this; entity.Team = team; entity.Position = position;
		Entities.Add(entity); AddChild(entity);
		return entity;
	}
	public override void _Process(double delta)
	{
		if (OS.GetCmdlineUserArgs().Contains("--capture-preview") && ++_previewFrames == 60)
		{
			GetViewport().GetTexture().GetImage().SavePng("res://preview.png");
			GetTree().Quit(); return;
		}
		if (_smokeTest && ++_smokeFrames == 180)
		{
			bool moved = Entities.Any(e => e.Team == 0 && !e.IsBuilding && e.Position.X > PlayerBase.Position.X + 14);
			bool produced = Production.Count == 0 && Entities.Count(e => e.Team == 0 && e.Kind == UnitKind.Humvee) == 2;
			bool earned = Credits > 4000 - Cost(UnitKind.Humvee);
			Hud.TogglePause(); bool paused = Paused; Hud.TogglePause();
			PlayerBase.TakeDamage(99999);
			bool defeat = Ended && !Won;
			bool passed = moved && produced && earned && paused && !Paused && defeat;
			GD.Print(passed ? "SMOKE PASS: scene, economy, production, movement, combat, pause, victory, defeat." : $"SMOKE FAIL: moved={moved}, produced={produced}, earned={earned}, paused={paused}, defeat={defeat}");
			GetTree().Quit(passed ? 0 : 1); return;
		}
		if (Ended) return;
		float dt = (float)delta;
		Vector3 pan = Vector3.Zero;
		if (Input.IsPhysicalKeyPressed(Key.W) || Input.IsPhysicalKeyPressed(Key.Up)) pan.Z -= 1;
		if (Input.IsPhysicalKeyPressed(Key.S) || Input.IsPhysicalKeyPressed(Key.Down)) pan.Z += 1;
		if (Input.IsPhysicalKeyPressed(Key.A) || Input.IsPhysicalKeyPressed(Key.Left)) pan.X -= 1;
		if (Input.IsPhysicalKeyPressed(Key.D) || Input.IsPhysicalKeyPressed(Key.Right)) pan.X += 1;
		_cameraRig.Position += _cameraRig.Basis * pan.Normalized() * dt * _zoom * .65f;
		if (Input.IsPhysicalKeyPressed(Key.Pageup)) SetElevation(Elevation - TiltKeySpeed * dt);
		if (Input.IsPhysicalKeyPressed(Key.Pagedown)) SetElevation(Elevation + TiltKeySpeed * dt);
		float limit = MapSize / 2 - 7;
		_cameraRig.Position = new(Mathf.Clamp(_cameraRig.Position.X, -limit, limit), 0, Mathf.Clamp(_cameraRig.Position.Z, -limit, limit));
		_incomeTime += dt;
		if (_incomeTime >= 1)
		{
			_incomeTime -= 1;
			Credits += Mine();
		}
		if (Production.Count > 0)
		{
			ProductionRemaining -= dt;
			if (ProductionRemaining <= 0)
			{
				var unit = RollOut(Production.Dequeue());
				ProductionRemaining = Production.Count > 0 ? BuildTime(Production.Peek()) : 0;
				Status = unit.DisplayName + " listo para recibir órdenes.";
			}
		}
		NextWave -= dt;
		if (NextWave <= 0) LaunchWave();
		TickConstruction(dt);
		TickAirports(dt);
		TickWorkshops(dt);
		UpdateRallyMarker();
		if (BuildMode &&(PlaceTruck == null || !IsInstanceValid(PlaceTruck) || !PlaceTruck.Alive)) { BuildMode = false; PlaceTruck = null; }
		_buildPreview.Visible = BuildMode;
		if (BuildMode)
		{
			var ground = GroundPoint(GetViewport().GetMousePosition());
			bool extractor = PlaceTruck?.BuildKind == UnitKind.Extractor;
			var spot = extractor ? Deposits.OrderBy(p => p.DistanceSquaredTo(ground)).First() : new Vector3(ground.X, 0, ground.Z);
			// A tower shows its firing range while it is placed.
			var placing = PlaceTruck?.BuildKind;
			_buildPreview.Scale = extractor ? Vector3.One : placing == UnitKind.DefenseTower ? Vector3.One * (DefenseTowerRange / 2.8f) : placing == UnitKind.MissileTower ? Vector3.One * (MissileTowerRange / 2.8f) : Vector3.One * 1.9f;
			_buildPreview.Position = spot + new Vector3(0, .2f, 0);
		}
	}

	public int DepositIndex(Vector3 position) => Deposits.Select((p, i) => (p, i)).OrderBy(x => x.p.DistanceSquaredTo(position)).First().i;
	public int TotalReserve => Mathf.RoundToInt(DepositReserve.Sum());
	private bool Mining(CombatEntity e) => e.Alive && e.Kind == UnitKind.Extractor && DepositReserve[DepositIndex(e.Position)] > 0;
	// Income per second for the player: base income plus every extractor whose deposit still has coins.
	public int Income => BaseIncome + Entities.Count(e => e.Team == 0 && Mining(e)) * ExtractorRate;
	// Extractors of both teams drain their deposit; only the player's yield is credited.
	private int Mine()
	{
		int gained = BaseIncome;
		foreach (var extractor in Entities.Where(Mining).ToList())
		{
			int i = DepositIndex(extractor.Position);
			float taken = Mathf.Min(ExtractorRate, DepositReserve[i]);
			DepositReserve[i] -= taken;
			if (extractor.Team == 0) gained += Mathf.RoundToInt(taken);
		}
		return gained;
	}
	public static int Cost(UnitKind kind) => kind switch { UnitKind.Humvee => 300, UnitKind.Abrams => 1000, UnitKind.Puma => 600, UnitKind.Leopard => 1500, UnitKind.Artillery => 2000, UnitKind.Truck => 800, UnitKind.Headquarters => HeadquartersCost, UnitKind.PowerPlant => PowerPlantCost, UnitKind.Airport => AirportCost, UnitKind.F35 => 2500, UnitKind.F22 => 3500, UnitKind.DefenseTower => DefenseTowerCost, UnitKind.MissileTower => MissileTowerCost, UnitKind.Workshop => WorkshopCost, _ => ExtractorCost };
	public static float BuildTime(UnitKind kind) => kind switch { UnitKind.Humvee => 4, UnitKind.Abrams => 7, UnitKind.Puma => 5, UnitKind.Leopard => 8, UnitKind.Truck => 6, UnitKind.Headquarters => 20, UnitKind.Extractor => 8, UnitKind.PowerPlant => 10, UnitKind.Airport => 15, UnitKind.F35 => 12, UnitKind.F22 => 15, UnitKind.MissileTower => 14, UnitKind.Workshop => 12, _ => 10 };

	public void Train(UnitKind kind)
	{
		if (Ended || Paused) return;
		if (Production.Count >= 8) { Status = "Cola completa: máximo 8 vehículos."; return; }
		if (Entities.Count(e => e.Team == 0 && !e.IsBuilding) + Production.Count >= 60) { Status = "Límite de ejército: 60 vehículos."; return; }
		if (Credits < Cost(kind)) { Status = "Monedas insuficientes."; return; }
		Credits -= Cost(kind);
		if (Production.Count == 0) ProductionRemaining = BuildTime(kind);
		Production.Enqueue(kind); Status = "Fabricación iniciada.";
	}

	// Fighters based at an airport, counting the ones it is still building: it has room for AirportCapacity.
	public int AirportOccupancy(CombatEntity airport) =>
		Entities.Count(e => e.Alive && e.IsAircraft && e.Home == airport) + airport.AirQueue.Count;

	public void TrainAircraft(CombatEntity airport, UnitKind kind)
	{
		if (Ended || Paused || !airport.Alive || airport.Kind != UnitKind.Airport) return;
		if (AirportOccupancy(airport) >= AirportCapacity) { Status = $"Aeropuerto completo: máximo {AirportCapacity} cazas."; return; }
		if (Credits < Cost(kind)) { Status = "Monedas insuficientes."; return; }
		Credits -= Cost(kind);
		if (airport.AirQueue.Count == 0) airport.AirRemaining = BuildTime(kind);
		airport.AirQueue.Enqueue(kind); Status = "Fabricación de caza iniciada.";
	}

	public static Vector3 PadPosition(CombatEntity airport, int index) => airport.Position + new Vector3(-4.8f + 2.4f * index, 0, .2f);

	private void TickAirports(float dt)
	{
		foreach (var airport in Entities.Where(e => e.Team == 0 && e.Kind == UnitKind.Airport && e.Alive && e.AirQueue.Count > 0).ToList())
		{
			airport.AirRemaining -= dt;
			if (airport.AirRemaining > 0) continue;
			var fighter = RollOutFighter(airport, airport.AirQueue.Dequeue());
			airport.AirRemaining = airport.AirQueue.Count > 0 ? BuildTime(airport.AirQueue.Peek()) : 0;
			Status = fighter.DisplayName + " listo en el aeropuerto.";
		}
	}

	// A new fighter appears parked on the first free spot of its airport.
	private CombatEntity RollOutFighter(CombatEntity airport, UnitKind kind)
	{
		var taken = Entities.Where(e => e.Alive && e.IsAircraft && e.Home == airport).Select(e => e.Pad).ToList();
		int index = Enumerable.Range(0, AirportCapacity).First(i => !taken.Contains(PadPosition(airport, i)));
		var fighter = Spawn(kind, 0, PadPosition(airport, index));
		fighter.Home = airport; fighter.Pad = fighter.Position; fighter.Destination = fighter.Position;
		return fighter;
	}

	private readonly Dictionary<CombatEntity, Tween> _doorTweens = new();

	// Rolls the headquarters door up, holds it while the vehicle leaves, then closes it.
	private void OpenDoor(CombatEntity headquarters)
	{
		if (headquarters.GetNodeOrNull<Node3D>("Body/DoorPivot") is not { } door) return;
		if (_doorTweens.TryGetValue(headquarters, out var running) && running.IsValid()) running.Kill();
		var tween = headquarters.CreateTween();
		tween.TweenProperty(door, "scale:y", .08f, .3);
		tween.TweenInterval(1.6);
		tween.TweenProperty(door, "scale:y", 1f, .5);
		_doorTweens[headquarters] = tween;
	}

	private void TickConstruction(float dt)
	{
		foreach (var truck in Entities.Where(e => e.Team == 0 && e.Kind == UnitKind.Truck && e.BuildKind != null && !e.BuildReady).ToList())
		{
			truck.BuildRemaining -= dt;
			if (truck.BuildRemaining <= 0)
			{
				truck.BuildRemaining = 0; truck.BuildReady = true;
				Status = $"{BuildingName(truck.BuildKind!.Value)} listo: pulsa READY para colocarlo.";
			}
		}
	}

	public static string BuildingName(UnitKind kind) => CombatEntity.NameOf(kind);

	// Power, in percent: the player starts with 100 and every standing power plant adds 30. Every other
	// building draws a share while it stands, and one under construction on a truck holds its share in reserve.
	public const int BasePower = 100, PowerPerPlant = 30;
	public int PowerCapacity => BasePower + Entities.Count(e => e.Team == 0 && e.Alive && e.Kind == UnitKind.PowerPlant) * PowerPerPlant;
	public static int PowerUse(UnitKind kind) => kind switch { UnitKind.Headquarters => 15, UnitKind.Airport => 10, UnitKind.Extractor => 5, UnitKind.DefenseTower => 5, UnitKind.MissileTower => 10, UnitKind.Workshop => 5, _ => 0 };
	public int PowerUsed => Entities.Where(e => e.Team == 0 && e.Alive && e.IsBuilding).Sum(e => PowerUse(e.Kind));
	public int PowerReserved => Entities.Where(e => e.Team == 0 && e.Alive && e.BuildKind != null).Sum(e => PowerUse(e.BuildKind!.Value));
	public int PowerFree => PowerCapacity - PowerUsed - PowerReserved;

	// Starts a building on an idle truck: pays up front, then counts down like a unit in production.
	public bool StartConstruction(CombatEntity truck, UnitKind kind)
	{
		if (Ended || Paused || truck.Kind != UnitKind.Truck || !truck.Alive) return false;
		if (kind != UnitKind.Extractor && kind != UnitKind.Headquarters && kind != UnitKind.PowerPlant && kind != UnitKind.Airport && kind != UnitKind.DefenseTower && kind != UnitKind.MissileTower && kind != UnitKind.Workshop) return false;
		if (truck.BuildKind != null) { Status = "Este Truck ya tiene una obra en curso."; return false; }
		if (PowerUse(kind) > PowerFree) { Status = $"Energía insuficiente: {BuildingName(kind)} necesita {PowerUse(kind)} % y quedan {Mathf.Max(0, PowerFree)} %."; return false; }
		if (Credits < Cost(kind)) { Status = "Monedas insuficientes."; return false; }
		Credits -= Cost(kind);
		truck.BuildKind = kind; truck.BuildRemaining = BuildTime(kind); truck.BuildReady = false;
		Status = $"Construcción de {BuildingName(kind)} iniciada.";
		return true;
	}

	// Enters the placement cursor for a finished building (the "Ready" button).
	public bool BeginPlacement(CombatEntity truck)
	{
		if (Ended || Paused || !truck.Alive || truck.BuildKind == null || !truck.BuildReady) return false;
		PlaceTruck = truck; BuildMode = true; AttackOrder = false;
		return true;
	}

	public bool PlaceBuilding(Vector3 position)
	{
		if (Ended || Paused || PlaceTruck == null || !IsInstanceValid(PlaceTruck) || !PlaceTruck.Alive || PlaceTruck.BuildKind is not UnitKind kind || !PlaceTruck.BuildReady) return false;
		Vector3 spot = position;
		if (kind == UnitKind.Extractor)
		{
			spot = Deposits.OrderBy(p => p.DistanceSquaredTo(position)).First();
			if (spot.DistanceTo(position) > 5) { Status = "Coloca el extractor sobre un depósito luminoso."; return false; }
			if (Entities.Any(e => e.Alive && e.IsBuilding && e.Position.DistanceTo(spot) < 5)) { Status = "Este depósito ya está ocupado."; return false; }
			if (DepositReserve[DepositIndex(spot)] <= 0) { Status = "Este depósito está agotado."; return false; }
			if (PlaceTruck.Position.DistanceTo(spot) > PlaceTruck.BuildRange) { Status = $"Acerca el Truck a menos de {PlaceTruck.BuildRange:0} m del depósito."; return false; }
		}
		else
		{
			float limit = MapSize / 2 - 8;
			spot = new(position.X, 0, position.Z);
			if (Mathf.Abs(spot.X) > limit || Mathf.Abs(spot.Z) > limit) { Status = "Demasiado cerca del borde del mapa."; return false; }
			if (PlaceTruck.Position.DistanceTo(spot) > PlaceTruck.BuildRange) { Status = $"Acerca el Truck a menos de {PlaceTruck.BuildRange:0} m del lugar."; return false; }
			if (Entities.Any(e => e.Alive && e.IsBuilding && e.Position.DistanceTo(spot) < BuildingSpacing(kind, e.Kind))) { Status = "Hay otro edificio demasiado cerca."; return false; }
			if (Deposits.Any(d => d.DistanceTo(spot) < (kind == UnitKind.Airport ? 10 : 7))) { Status = "No se puede construir sobre un depósito."; return false; }
		}
		Spawn(kind, 0, spot);
		PlaceTruck.BuildKind = null; PlaceTruck.BuildReady = false; PlaceTruck.BuildRemaining = 0;
		PlaceTruck = null; BuildMode = false;
		Status = kind == UnitKind.Extractor ? $"Extractor operativo. +{ExtractorRate} monedas por segundo." : kind == UnitKind.PowerPlant ? $"Estación eléctrica operativa. +{PowerPerPlant} % de energía." : kind == UnitKind.DefenseTower ? "Torre defensora operativa: dispara sola a los enemigos a su alcance." : kind == UnitKind.MissileTower ? "Torre de misiles operativa: lanza misiles guiados a los enemigos a su alcance." : kind == UnitKind.Workshop ? "Taller operativo: lleva un vehículo a su plataforma para repararlo y mejorarlo." : kind == UnitKind.Airport ? $"Aeropuerto operativo: selecciónalo para fabricar cazas (máximo {AirportCapacity})." : "Nuevo centro de mando operativo.";
		return true;
	}

	// Minimum distance between two building centres: the airport needs room for its runway, a tower is small.
	private static float BuildingSpacing(UnitKind a, UnitKind b) =>
		a == UnitKind.Airport || b == UnitKind.Airport ? 15 : IsTower(a) || IsTower(b) ? 7 : 11;
	private static bool IsTower(UnitKind kind) => kind == UnitKind.DefenseTower || kind == UnitKind.MissileTower;

	private void LaunchWave()
	{
		Wave++; NextWave = Mathf.Max(30, 65 - Wave * 3);
		for (int i = 0; i < Math.Min(3 + Wave, 12); i++)
		{
			var unit = Spawn(i % 4 == 3 ? UnitKind.Artillery : i % 3 == 0 ? UnitKind.Humvee : UnitKind.Abrams, 1, EnemyBase.Position + new Vector3(-8 + i % 4 * 4, 0, 9 + i / 4 * 4));
			unit.Destination = PlayerBase.Position; unit.Moving = true; unit.AttackMove = true;
		}
		Status = $"ALERTA · Oleada {Wave} en marcha desde el mando enemigo.";
	}

	public CombatEntity? NearestEnemy(CombatEntity source, float range) => Entities
		.Where(e => e.Alive && e.Team != source.Team && e.Position.DistanceTo(source.Position) <= range + e.Radius)
		.OrderBy(e => e.Position.DistanceSquaredTo(source.Position)).FirstOrDefault();

	public void Shoot(CombatEntity source, CombatEntity target)
	{
		if (source.Kind == UnitKind.MissileTower || source.IsAircraft) { LaunchMissile(source, target, source.Damage); return; }
		Vector3 start = source.VisualCenter + new Vector3(0, source.IsBuilding ? 3 : source.IsAircraft ? .5f : 1.5f, 0);
		bool artillery = source.Kind == UnitKind.Artillery;
		bool tank = source.Kind == UnitKind.Abrams || source.Kind == UnitKind.Leopard || source.Kind == UnitKind.Puma;
		if (artillery)
		{
			// A lobbed shell: the splash lands where the target stood when it was fired, once the shell arrives.
			Vector3 aim = target.Position; float damage = source.Damage; int team = source.Team;
			Tracer(source, start, target, .192f, 2, () =>
			{
				foreach (var victim in Entities.ToArray())
					if (victim.Alive && victim.Team != team && victim.Position.DistanceTo(aim) <= 3.5f) victim.TakeDamage(damage);
			});
			return;
		}
		Tracer(source, start, target, tank ? .11f : .07f, 1);
		target.TakeDamage(source.Damage);
	}

	// A shot's tracer from the muzzle to the target's hull and the burst where it hits; weight scales the
	// burst (2 for artillery, below 1 for a machine-gun round).
	private void Tracer(CombatEntity source, Vector3 start, CombatEntity target, float width, float weight, System.Action? onLand = null)
	{
		Vector3 impactSide = (source.Position - target.Position).Normalized();
		Vector3 end = target.VisualCenter + new Vector3(0, target.IsBuilding ? 1.8f : target.IsAircraft ? .5f : 1.1f, 0) + impactSide * target.Radius;
		// A visible round flies to the hull; the burst plays when it arrives. Artillery shells are bigger and slower.
		var bullet = new Bullet
		{
			Position = start, End = end, Tint = source.Team == 0 ? Visuals.Cyan : Visuals.Red,
			Speed = weight > 1 ? 40 : 75, ArcHeight = weight > 1 ? Mathf.Clamp(start.DistanceTo(end) * .4f, 3, 18) : 0, Width = Mathf.Max(width * 1.4f, .08f), Length = weight > 1 ? 1.32f : weight < 1 ? .4f : width > .1f ? .95f : .6f
		};
		bullet.OnHit = () => { SpawnImpact(end, weight); onLand?.Invoke(); };
		AddChild(bullet);
	}

	private void SpawnImpact(Vector3 end, float weight)
	{
		_pixelImpactScene ??= GD.Load<PackedScene>("res://Scenes/Effects/PixelImpact.tscn");
		var impact = _pixelImpactScene.Instantiate<PixelImpact>();
		impact.Position = end;
		if (weight > 1)
		{
			impact.Amount = 20;
			impact.InitialVelocityMax = 6;
			impact.ScaleAmountMin = .85f;
			impact.ScaleAmountMax = 1.7f;
		}
		else if (weight < 1)
		{
			impact.Amount = Mathf.Max(2, impact.Amount / 2);
			impact.ScaleAmountMin *= .6f;
			impact.ScaleAmountMax *= .6f;
		}
		// Keep the burst in the battlefield so a lethal hit cannot delete it with its target.
		AddChild(impact);
	}

	// Missile towers and fighters launch guided missiles, alternating left and right; damage lands on impact.
	// A vehicle's missile turret launches from its roof (from).
	private bool _leftPod;
	private void LaunchMissile(CombatEntity source, CombatEntity target, float damage, Vector3? from = null)
	{
		var toward = target.Position - source.Position; toward.Y = 0;
		toward = toward.LengthSquared() > .01f ? toward.Normalized() : Vector3.Forward;
		_leftPod = !_leftPod;
		var side = toward.Cross(Vector3.Up) * (_leftPod ? -.62f : .62f);
		var missile = new Missile { Battle = this, Source = source, Target = target, Damage = damage, Team = source.Team };
		// Towers fire from their pods; fighters from under alternate wings; roof turrets from alternate tubes.
		missile.Position = from is { } muzzle ? muzzle + side * .35f
			: source.IsAircraft ? source.VisualCenter + new Vector3(0, -.3f, 0) + side * .9f : source.Position + new Vector3(0, 4.4f, 0) + toward * 1.2f + side;
		AddChild(missile);
	}

	// A shot from a vehicle's workshop upgrade: a machine-gun round, or a guided missile.
	public void FireUpgrade(CombatEntity source, CombatEntity target)
	{
		float damage = CombatEntity.UpgradeDamage(source.Upgrade);
		if (source.Upgrade == VehicleUpgrade.MissileLauncher) { LaunchMissile(source, target, damage, source.UpgradeMuzzle); return; }
		Tracer(source, source.UpgradeMuzzle, target, .04f, .5f);
		target.TakeDamage(damage);
	}

	// Workshop: a ground vehicle standing still on the platform is repaired a share of its health every
	// second, and can be fitted with one upgrade.
	public const float WorkshopPadRadius = 1.6f, RepairShare = .05f;
	public static int UpgradeCost(VehicleUpgrade upgrade) => upgrade == VehicleUpgrade.MachineGun ? MachineGunCost : MissileLauncherCost;

	// The vehicle on a workshop's platform: one of its team's ground vehicles, stopped near the centre.
	public CombatEntity? VehicleOnPad(CombatEntity workshop) => Entities
		.Where(e => e.Alive && e.Team == workshop.Team && !e.IsBuilding && !e.IsAircraft && !e.Moving && e.Position.DistanceTo(workshop.Position) < WorkshopPadRadius)
		.OrderBy(e => e.Position.DistanceSquaredTo(workshop.Position)).FirstOrDefault();

	public CombatEntity? WorkshopUnder(CombatEntity vehicle) => vehicle.IsBuilding || vehicle.IsAircraft ? null
		: Entities.FirstOrDefault(w => w.Alive && w.Kind == UnitKind.Workshop && w.Team == vehicle.Team && VehicleOnPad(w) == vehicle);

	// The vehicle the workshop menu is for: the one on the platform of a selected workshop, or a selected
	// vehicle that is on a platform.
	public CombatEntity? SelectedWorkshopVehicle => Selection
		.Where(e => e.Alive && e.Team == 0)
		.Select(e => e.Kind == UnitKind.Workshop ? VehicleOnPad(e) : WorkshopUnder(e) != null ? e : null)
		.FirstOrDefault(v => v != null);

	private readonly Dictionary<CombatEntity, float> _weldTimers = new();
	private void TickWorkshops(float dt)
	{
		foreach (var workshop in Entities.Where(e => e.Alive && e.Kind == UnitKind.Workshop).ToList())
		{
			var vehicle = VehicleOnPad(workshop);
			bool repairing = vehicle != null && vehicle.Health < vehicle.MaxHealth;
			if (repairing) vehicle!.Health = Mathf.Min(vehicle.MaxHealth, vehicle.Health + vehicle.MaxHealth * RepairShare * dt);
			// Welding while it works: a flickering light from the hoist and sparks off the hull.
			if (workshop.GetNodeOrNull<OmniLight3D>("Body/WeldLight") is { } light) light.LightEnergy = repairing ? _rng.RandfRange(.8f, 3.2f) : 0;
			_weldTimers.TryGetValue(workshop, out float timer);
			timer -= dt;
			if (repairing && timer <= 0)
			{
				timer = .35f;
				Effects.WeldSparks(this, vehicle!.Position + new Vector3(_rng.RandfRange(-.7f, .7f), _rng.RandfRange(1.1f, 1.9f), _rng.RandfRange(-.9f, .9f)));
			}
			_weldTimers[workshop] = timer;
		}
	}

	public bool BuyUpgrade(CombatEntity vehicle, VehicleUpgrade upgrade)
	{
		if (Ended || Paused || upgrade == VehicleUpgrade.None || !vehicle.Alive || vehicle.Team != 0) return false;
		if (WorkshopUnder(vehicle) == null) { Status = "Lleva el vehículo a la plataforma de un taller para mejorarlo."; return false; }
		if (vehicle.Upgrade != VehicleUpgrade.None) { Status = $"{vehicle.DisplayName} ya lleva {CombatEntity.UpgradeName(vehicle.Upgrade)}."; return false; }
		if (Credits < UpgradeCost(upgrade)) { Status = "Monedas insuficientes."; return false; }
		Credits -= UpgradeCost(upgrade);
		vehicle.InstallUpgrade(upgrade);
		Status = $"{CombatEntity.UpgradeName(upgrade)} instalada en {vehicle.DisplayName}.";
		return true;
	}

	public void MissileImpact(Missile missile)
	{
		Effects.MissileExplosion(this, missile.Position, missile.Team);
		if (missile.Target is { } target && IsInstanceValid(target) && target.Alive && target.Team != missile.Team) target.TakeDamage(missile.Damage);
	}

	private PackedScene? _pixelDestructionScene;
	public void DestroyEntity(CombatEntity entity)
	{
		_pixelDestructionScene ??= GD.Load<PackedScene>("res://Scenes/Effects/PixelDestruction.tscn");
		var explosion = _pixelDestructionScene.Instantiate<PixelImpact>();
		explosion.Position = entity.VisualCenter + Vector3.Up * (entity.IsBuilding ? 1.8f : 1.0f);
		if (entity.IsBuilding)
		{
			explosion.Amount = 72;
			explosion.Lifetime = 1.1;
			explosion.InitialVelocityMin *= 1.4f;
			explosion.InitialVelocityMax *= 1.4f;
			explosion.ScaleAmountMin *= 1.4f;
			explosion.ScaleAmountMax *= 1.4f;
		}
		// Lives independently of the destroyed unit and cleans itself up when finished.
		AddChild(explosion);
		Selection.Remove(entity); Entities.Remove(entity); _doorTweens.Remove(entity); _weldTimers.Remove(entity);
		if (entity.Team == 1 && !entity.IsBuilding)
		{
			int bounty = Cost(entity.Kind) / 10;
			Credits += bounty; Status = $"{entity.DisplayName} enemigo destruido · +{bounty} monedas.";
		}
		if (entity.Kind == UnitKind.Headquarters && Entities.FirstOrDefault(e => e.Kind == UnitKind.Headquarters && e.Team == entity.Team && e.Alive) is { } survivor)
		{
			if (entity.Team == 0) PlayerBase = survivor; else EnemyBase = survivor;
			Status = "Centro de mando perdido, pero queda otro en pie.";
		}
		else if (entity.Kind == UnitKind.Headquarters)
		{
			Ended = true; Won = entity.Team == 1;
			Status = Won ? "VICTORIA · Mando enemigo destruido" : "DERROTA · Hemos perdido el centro de mando";
			BuildMode = false; _buildPreview.Visible = false;
		}
		if (PlaceTruck == entity) { PlaceTruck = null; BuildMode = false; }
		entity.QueueFree();
	}

	public Vector3 GroundPoint(Vector2 screen)
	{
		var origin = Camera.ProjectRayOrigin(screen); var direction = Camera.ProjectRayNormal(screen);
		if (Mathf.Abs(direction.Y) < .001f) return Vector3.Zero;
		return origin + direction * (-origin.Y / direction.Y);
	}

	private CombatEntity? HeadquartersAt(Vector2 screen)
	{
		var point = GroundPoint(screen);
		return Entities.FirstOrDefault(e => e.Team == 0 && e.Kind == UnitKind.Headquarters && e.Alive && e.Position.DistanceTo(point) < e.Radius + 1);
	}

	// The main headquarters is where new vehicles roll out (double right-click on one to choose it).
	public void SetMainBase(CombatEntity headquarters)
	{
		if (headquarters.Team != 0 || headquarters.Kind != UnitKind.Headquarters || !headquarters.Alive) return;
		PlayerBase = headquarters;
		Status = "Centro de mando principal cambiado: los vehículos saldrán de aquí.";
	}

	// Vehicles roll out through the main headquarters door (front face, -Z), then head for its rally.
	private CombatEntity RollOut(UnitKind kind)
	{
		var unit = Spawn(kind, 0, PlayerBase.Position + PlayerBase.Basis * new Vector3(0, 0, -2.4f));
		OpenDoor(PlayerBase);
		unit.Moving = true;
		if (RallyTargetOf(PlayerBase) is { } target && unit.Damage > 0) { unit.Target = target; unit.Destination = target.Position; }
		else if (PlayerBase.Rally is { } rally) { unit.Destination = rally; unit.AttackMove = PlayerBase.RallyTarget != null && unit.Damage > 0; }
		else unit.Destination = PlayerBase.Position + PlayerBase.Basis * new Vector3(_rng.RandfRange(-8, 8), 0, -13);
		return unit;
	}

	public static CombatEntity? RallyTargetOf(CombatEntity headquarters) =>
		headquarters.RallyTarget is { } target && IsInstanceValid(target) && target.Alive ? target : null;

	// Right-click with headquarters selected: their new vehicles drive to that point, or attack the enemy
	// clicked there. Right-clicking one of those headquarters clears the rally.
	public void SetRally(Vector3 position)
	{
		var bases = Selection.Where(e => e.Alive && e.Team == 0 && e.Kind == UnitKind.Headquarters).ToArray();
		if (bases.Length == 0) return;
		bool clear = bases.Any(b => b.Position.DistanceTo(position) < b.Radius + 1);
		var target = clear ? null : EnemyAt(position);
		float limit = MapSize / 2 - 3;
		foreach (var headquarters in bases)
		{
			headquarters.Rally = clear ? null : new(Mathf.Clamp(position.X, -limit, limit), 0, Mathf.Clamp(position.Z, -limit, limit));
			headquarters.RallyTarget = target;
		}
		Status = clear ? "Punto de reunión eliminado: los vehículos esperarán junto a la puerta."
			: target != null ? $"Punto de reunión: los vehículos nuevos atacarán {target.DisplayName} enemigo."
			: "Punto de reunión fijado: los vehículos nuevos irán allí.";
		if (target != null) MarkTarget(target);
		else if (!clear) MarkGround(position, Visuals.Cyan);
	}

	private void UpdateRallyMarker()
	{
		var headquarters = Selection.FirstOrDefault(e => e.Kind == UnitKind.Headquarters && e.Alive && e.Rally != null);
		_rallyMarker.Visible = headquarters != null;
		if (headquarters == null) return;
		var target = RallyTargetOf(headquarters);
		_rallyMarker.Position = (target?.Position ?? headquarters.Rally!.Value) + new Vector3(0, .12f, 0);
		_rallyMarker.Scale = Vector3.One * (target != null ? (target.Radius + .6f) / 1.4f : 1);
		var material = (StandardMaterial3D)_rallyMarker.MaterialOverride;
		material.AlbedoColor = material.Emission = target != null ? Visuals.Red : Visuals.Cyan;
	}

	public void CenterCamera(Vector3 position) => _cameraRig.Position = new(position.X, 0, position.Z);

	// Tilts the camera around the point it looks at. The camera is orthographic, so moving it back does not
	// change the view; it only has to stay far enough that the bottom edge of the view still starts above
	// the ground, and see far enough for the top edge to reach the ground when it is low.
	public void SetElevation(float degrees)
	{
		Elevation = Mathf.Clamp(degrees, MinElevation, MaxElevation);
		float angle = Mathf.DegToRad(Elevation), sin = Mathf.Sin(angle), cos = Mathf.Cos(angle), half = Camera.Size / 2;
		float distance = Mathf.Max(_cameraDistance, (half * cos + 3) / sin);
		Camera.Position = new(0, distance * sin, distance * cos);
		Camera.Rotation = new(-angle, 0, 0);
		Camera.Far = Mathf.Max(350, (distance * sin + half * cos) / sin + 40);
	}

	public override void _Input(InputEvent input)
	{
		if (input is InputEventKey key && key.Pressed && !key.Echo)
		{
			if (key.Keycode == Key.Escape)
			{
				if (BuildMode || AttackOrder) { BuildMode = false; AttackOrder = false; }
				else Hud.TogglePause();
				GetViewport().SetInputAsHandled();
			}
		}
		// Hold the middle button and drag: sideways orbits the camera 360 degrees, up and down tilts it.
		if (input is InputEventMouseButton middle && middle.ButtonIndex == MouseButton.Middle)
			_rotating = middle.Pressed && !Ended && !Paused;
		if (input is InputEventMouseMotion orbit && _rotating)
		{
			if (Ended || Paused) _rotating = false;
			else { _cameraRig.RotateY(-orbit.Relative.X * .006f); SetElevation(Elevation + orbit.Relative.Y * .25f); }
		}
		// Release a selection even when the pointer ends over a HUD panel.
		if (input is InputEventMouseButton release && !release.Pressed && release.ButtonIndex == MouseButton.Left && Dragging)
		{
			DragEnd = release.Position; FinishSelection(release.ShiftPressed); Dragging = false;
		}
	}

	public override void _UnhandledInput(InputEvent input)
	{
		if (Ended || Paused) return;
		if (input is InputEventMouseMotion motion && Dragging) DragEnd = motion.Position;
		if (input is InputEventMouseButton mouse && mouse.Pressed)
		{
			if (mouse.ButtonIndex == MouseButton.WheelUp || mouse.ButtonIndex == MouseButton.WheelDown)
			{ _zoom = Mathf.Clamp(_zoom + (mouse.ButtonIndex == MouseButton.WheelUp ? -4 : 4), 26, 90); Camera.Size = _zoom; SetElevation(Elevation); }
			if (mouse.ButtonIndex == MouseButton.Left)
			{
				if (BuildMode) PlaceBuilding(GroundPoint(mouse.Position));
				else if (AttackOrder) { IssueOrder(GroundPoint(mouse.Position), true); AttackOrder = false; }
				else { DragStart = DragEnd = mouse.Position; Dragging = true; }
			}
			if (mouse.ButtonIndex == MouseButton.Right)
			{
				if (BuildMode || AttackOrder) { BuildMode = false; AttackOrder = false; }
				else if (mouse.DoubleClick && HeadquartersAt(mouse.Position) is { } headquarters) SetMainBase(headquarters);
				else { IssueOrder(GroundPoint(mouse.Position), false); SetRally(GroundPoint(mouse.Position)); }
			}
		}
		if (input is InputEventKey key && key.Pressed && !key.Echo)
		{
			switch (key.Keycode)
			{
				case Key.Q when HeadquartersSelected: Train(UnitKind.Humvee); break;
				case Key.E when HeadquartersSelected: Train(UnitKind.Abrams); break;
				case Key.T when HeadquartersSelected: Train(UnitKind.Puma); break;
				case Key.L when HeadquartersSelected: Train(UnitKind.Leopard); break;
				case Key.R when HeadquartersSelected: Train(UnitKind.Artillery); break;
				case Key.V when HeadquartersSelected: Train(UnitKind.Truck); break;
				case Key.F: AttackOrder = true; BuildMode = false; Status = "Haz clic en el destino para avanzar atacando."; break;
				case Key.X: foreach (var unit in Selection) { unit.Moving = false; unit.Target = null; } break;
				case Key.Space: CenterCamera(PlayerBase.Position); break;
				case Key.Tab: SetSelection(Entities.Where(e => e.Team == 0 && !e.IsBuilding)); break;
			}
			if (key.Keycode >= Key.Key1 && key.Keycode <= Key.Key5)
			{
				int group = (int)key.Keycode - (int)Key.Key1;
				if (key.CtrlPressed) _groups[group] = Selection.ToList();
				else if (_groups.TryGetValue(group, out var units)) SetSelection(units.Where(e => IsInstanceValid(e) && e.Alive));
			}
		}
	}

	private void FinishSelection(bool additive)
	{
		var rect = new Rect2(DragStart, DragEnd - DragStart).Abs();
		IEnumerable<CombatEntity> chosen;
		if (rect.Size.Length() < 8)
		{
			var point = GroundPoint(DragEnd);
			// Fighters are picked where they are drawn, which is above their ground position while flying.
			var fighter = Entities.Where(e => e.Team == 0 && e.IsAircraft && !Camera.IsPositionBehind(e.VisualCenter) && Camera.UnprojectPosition(e.VisualCenter).DistanceTo(DragEnd) < 28)
				.OrderBy(e => Camera.UnprojectPosition(e.VisualCenter).DistanceSquaredTo(DragEnd)).Take(1).ToList();
			chosen = fighter.Count > 0 ? fighter : Entities.Where(e => e.Team == 0 && !e.IsAircraft && e.Position.DistanceTo(point) < e.Radius + 1).OrderBy(e => e.Position.DistanceSquaredTo(point)).Take(1);
		}
		else chosen = Entities.Where(e => e.Team == 0 && !e.IsBuilding && !Camera.IsPositionBehind(e.VisualCenter) && rect.HasPoint(Camera.UnprojectPosition(e.VisualCenter)));
		SetSelection(additive ? Selection.Concat(chosen).Distinct().ToArray() : chosen.ToArray());
	}

	public void SetSelection(IEnumerable<CombatEntity> entities)
	{
		var list = entities.ToList();
		foreach (var unit in Selection) unit.Selected = false;
		Selection.Clear();
		foreach (var unit in list) { unit.Selected = true; Selection.Add(unit); }
	}

	// Map scenery that ground vehicles cannot drive through: every tree and rock, as a circle on the ground.
	public readonly record struct Obstacle(Vector3 Center, float Radius);
	public readonly List<Obstacle> Obstacles = new();
	private const float ObstacleCell = 8, TreeRadius = 1.8f, CactusRadius = .7f, MinRockRadius = .35f;
	private readonly Dictionary<Vector2I, List<Obstacle>> _obstacleGrid = new();
	public NavGrid? Nav;

	// Route searches are spread over frames: a whole column ordered at once does not stall one frame.
	private const int PathSearchesPerFrame = 4;
	private ulong _pathFrame;
	private int _pathSearches;
	public bool TakePathSearch()
	{
		ulong frame = Engine.GetPhysicsFrames();
		if (frame != _pathFrame) { _pathFrame = frame; _pathSearches = 0; }
		return _pathSearches++ < PathSearchesPerFrame;
	}

	private void CollectObstacles(Node3D map)
	{
		foreach (var node in map.FindChildren("*", "Node3D", true, false).OfType<Node3D>())
		{
			if (node.GetParent() is Node { Name: var group } && group == "Trees")
				AddObstacle(ToLocal(node.GlobalPosition), TreeRadius * node.GlobalBasis.Scale.X);
			else if (node.GetParent() is Node { Name: var desert } && desert == "Cacti")
				AddObstacle(ToLocal(node.GlobalPosition), CactusRadius * node.GlobalBasis.Scale.X);
			else if (node is MeshInstance3D { Mesh: not null } rock && rock.Name.ToString().Contains("Rock"))
			{
				// The rock's footprint, from its own size and scale: a circle as wide as its average half-width.
				var size = rock.GetAabb().Size * rock.GlobalBasis.Scale;
				float radius = (size.X + size.Z) / 4;
				if (radius >= MinRockRadius) AddObstacle(ToLocal((rock.GlobalTransform * rock.GetAabb()).GetCenter()), radius);
			}
		}
	}

	private void AddObstacle(Vector3 center, float radius)
	{
		var obstacle = new Obstacle(new(center.X, 0, center.Z), radius);
		Obstacles.Add(obstacle);
		var from = CellOf(obstacle.Center - new Vector3(radius, 0, radius));
		var to = CellOf(obstacle.Center + new Vector3(radius, 0, radius));
		for (int x = from.X; x <= to.X; x++)
			for (int z = from.Y; z <= to.Y; z++)
			{
				if (!_obstacleGrid.TryGetValue(new(x, z), out var cell)) _obstacleGrid[new(x, z)] = cell = new();
				cell.Add(obstacle);
			}
	}

	private static Vector2I CellOf(Vector3 p) => new(Mathf.FloorToInt(p.X / ObstacleCell), Mathf.FloorToInt(p.Z / ObstacleCell));

	// Obstacles whose circle may come within reach of a point. The list is reused by the next call:
	// read it before asking again.
	private readonly List<Obstacle> _nearby = new();
	private readonly HashSet<Obstacle> _nearbySeen = new();
	public List<Obstacle> ObstaclesNear(Vector3 point, float reach)
	{
		_nearby.Clear(); _nearbySeen.Clear();
		var from = CellOf(point - new Vector3(reach, 0, reach));
		var to = CellOf(point + new Vector3(reach, 0, reach));
		for (int x = from.X; x <= to.X; x++)
			for (int z = from.Y; z <= to.Y; z++)
				if (_obstacleGrid.TryGetValue(new(x, z), out var cell))
					foreach (var obstacle in cell)
						if (_nearbySeen.Add(obstacle)) _nearby.Add(obstacle);
		return _nearby;
	}

	// Moves a point just outside any tree or rock it falls on, so a vehicle sent there can arrive.
	public Vector3 FreeSpot(Vector3 point, float radius)
	{
		for (int pass = 0; pass < 4; pass++)
		{
			bool moved = false;
			foreach (var obstacle in ObstaclesNear(point, radius + 4))
			{
				var away = point - obstacle.Center; away.Y = 0;
				float gap = obstacle.Radius + radius + .2f, distance = away.Length();
				if (distance >= gap) continue;
				point = obstacle.Center + (distance > .01f ? away / distance : Vector3.Right) * gap;
				moved = true;
			}
			if (!moved) break;
		}
		return point;
	}

	public void IssueOrder(Vector3 position, bool attackMove)
	{
		if (Ended || Paused) return;
		var units = Selection.Where(e => e.Alive && e.Team == 0 && !e.IsBuilding).ToArray();
		if (units.Length == 0) return;
		var target = EnemyAt(position);
		// Right-click on one of our workshops: the column ends with its leader parked on the platform centre.
		var workshop = Entities.FirstOrDefault(e => e.Alive && e.Team == 0 && e.Kind == UnitKind.Workshop && e.Position.DistanceTo(position) < e.Radius);
		if (workshop != null) position = workshop.Position;
		float limit = MapSize / 2 - 3, back = 0;
		// Fighters fly straight there instead of joining the column, spread around the clicked point.
		var aircraft = units.Where(e => e.IsAircraft).ToArray();
		for (int i = 0; i < aircraft.Length; i++)
		{
			var spot = position + (i == 0 ? Vector3.Zero : new Vector3(Mathf.Cos(i * 2.4f), 0, Mathf.Sin(i * 2.4f)) * 3.2f);
			aircraft[i].Target = target; aircraft[i].Follow = null;
			aircraft[i].Destination = new(Mathf.Clamp(spot.X, -limit, limit), 0, Mathf.Clamp(spot.Z, -limit, limit));
			aircraft[i].Moving = true; aircraft[i].AttackMove = attackMove;
		}
		units = units.Where(e => !e.IsAircraft).ToArray();
		Status = target != null ? "Objetivo fijado." : workshop != null && units.Length > 0 ? "Rumbo al taller: en la plataforma se repara y se puede mejorar." : attackMove ? "Avanzando con ataque automático." : units.Length > 0 ? "Desplazamiento en columna." : "Cazas en vuelo.";
		if (target != null) MarkTarget(target);
		else MarkGround(position, attackMove ? Visuals.Red : Visuals.Cyan);
		if (units.Length == 0) return;
		// Single-file column: the vehicle nearest the destination leads, each other one follows the one
		// ahead of it, and they stop in a line ending at the clicked point.
		var centre = units.Aggregate(Vector3.Zero, (sum, e) => sum + e.Position) / units.Length;
		var heading = new Vector3(position.X - centre.X, 0, position.Z - centre.Z);
		heading = heading.LengthSquared() > .01f ? heading.Normalized() : Vector3.Forward;
		units = units.OrderBy(e => e.Position.DistanceSquaredTo(position)).ToArray();
		for (int i = 0; i < units.Length; i++)
		{
			var unit = units[i];
			if (i > 0) back += units[i - 1].Radius + unit.Radius + .8f;
			var slot = position - heading * back;
			unit.Target = target;
			unit.Destination = FreeSpot(new(Mathf.Clamp(slot.X, -limit, limit), 0, Mathf.Clamp(slot.Z, -limit, limit)), unit.Radius);
			unit.Follow = i > 0 && target == null ? units[i - 1] : null;
			unit.FollowGap = i > 0 ? units[i - 1].Radius + unit.Radius + .8f : 0;
			unit.Heading = heading;
			unit.Moving = true; unit.AttackMove = attackMove;
		}
	}

	private CombatEntity? EnemyAt(Vector3 position) => Entities.Where(e => e.Alive && e.Team == 1 && e.Position.DistanceTo(position) < e.Radius + 1)
		.OrderBy(e => e.Position.DistanceSquaredTo(position)).FirstOrDefault();

	private void MarkTarget(CombatEntity target)
	{
		var click = target.GetNodeOrNull<AttackClick>("AttackClick");
		if (click == null || click.IsQueuedForDeletion())
		{
			if (click != null) click.Name = "ExpiredAttackClick";
			click = GD.Load<PackedScene>("res://Scenes/Effects/AttackClick.tscn").Instantiate<AttackClick>();
			target.AddChild(click);
		}
		click.Play(target.Radius);
	}

	// Arrowheads closing in on the clicked point (see MoveMarker).
	private void MarkGround(Vector3 position, Color color)
	{
		// Grown with the zoom so it keeps about the same size on screen.
		// An attack-move (red) keeps a larger marker than a plain move.
		float size = color == Visuals.Red ? Mathf.Max(.7f, Camera.Size / 28) : Mathf.Max(.28f, Camera.Size / 70);
		MoveMarker.Play(this, position, color).Scale = Vector3.One * size;
	}

	private void RunSmokeChecks()
	{
		try
		{
			if (Entities.Count != 10 || Income != BaseIncome + ExtractorRate) throw new Exception("Initial economy/entities");
			if (PowerUsed != PowerUse(UnitKind.Headquarters) + PowerUse(UnitKind.Extractor) || PowerReserved != 0) throw new Exception("Initial power");
			var editedTank = AbramsScene.Instantiate<CombatEntity>();
			editedTank.MaxHealth = 333;
			editedTank.Range = 17;
			editedTank.Team = 1;
			AddChild(editedTank);
			var editedRing = (TorusMesh)editedTank.GetNode<MeshInstance3D>("AttackRange").Mesh;
			var originalTank = Entities.First(e => e.Kind == UnitKind.Abrams && e.Team == 0);
			var originalRing = (TorusMesh)originalTank.GetNode<MeshInstance3D>("AttackRange").Mesh;
			if (editedTank.Health != 333 || !Mathf.IsEqualApprox(editedRing.OuterRadius, 17.045f)
				|| !Mathf.IsEqualApprox(originalRing.OuterRadius, originalTank.Range + .045f)
				|| editedRing == originalRing) throw new Exception("Scene overrides / independent range meshes");
			var originalColor = ((StandardMaterial3D)originalTank.GetNode<MeshInstance3D>("Body/LeftTrim").MaterialOverride).AlbedoColor;
			var enemyColor = ((StandardMaterial3D)editedTank.GetNode<MeshInstance3D>("Body/LeftTrim").MaterialOverride).AlbedoColor;
			if (originalColor != Visuals.Cyan || enemyColor != Visuals.Red) throw new Exception("Independent team materials");
			editedTank.Free();
			Train(UnitKind.Humvee);
			if (Credits != 4000 - Cost(UnitKind.Humvee) || Production.Count != 1) throw new Exception("Production payment");
			ProductionRemaining = .01f;
			var truck = Spawn(UnitKind.Truck, 0, Deposits[1] + new Vector3(4, 0, 0));
			int beforeBuild = Credits;
			if (!StartConstruction(truck, UnitKind.Extractor) || Credits != beforeBuild - ExtractorCost || truck.BuildReady) throw new Exception("Truck construction payment");
			if (StartConstruction(truck, UnitKind.Headquarters)) throw new Exception("Truck busy");
			if (BeginPlacement(truck)) throw new Exception("Placement before ready");
			truck.BuildRemaining = .01f; _incomeTime = 0;
			TickConstruction(.05f);
			if (!truck.BuildReady) throw new Exception("Truck countdown");
			if (!BeginPlacement(truck) || !BuildMode) throw new Exception("Placement mode");
			if (PlaceBuilding(Deposits[1] + new Vector3(0, 0, 12))) throw new Exception("Extractor off deposit");
			if (!PlaceBuilding(Deposits[1]) || Income != BaseIncome + 2 * ExtractorRate) throw new Exception("Extractor construction");
			int before = Credits;
			truck.BuildKind = UnitKind.Extractor; truck.BuildReady = true;
			if (BeginPlacement(truck) && PlaceBuilding(Deposits[1]) || Credits != before) throw new Exception("Duplicate extractor");
			truck.BuildKind = null; truck.BuildReady = false; BuildMode = false; PlaceTruck = null;
			var fillers = Enumerable.Range(0, 5).Select(i => Spawn(UnitKind.Headquarters, 0, new Vector3(i * 12, 0, MapSize / 2 - 10))).ToList();
			int beforePower = Credits;
			if (PowerUsed != PowerCapacity || StartConstruction(truck, UnitKind.Extractor) || Credits != beforePower || truck.BuildKind != null) throw new Exception("Power limit");
			fillers.Add(Spawn(UnitKind.PowerPlant, 0, new Vector3(-24, 0, MapSize / 2 - 10)));
			if (PowerCapacity != BasePower + PowerPerPlant || !StartConstruction(truck, UnitKind.Extractor) || PowerReserved != PowerUse(UnitKind.Extractor))
				throw new Exception("Power plant capacity");
			truck.BuildKind = null; truck.BuildRemaining = 0;
			foreach (var filler in fillers) { Entities.Remove(filler); filler.QueueFree(); }
			var airport = Spawn(UnitKind.Airport, 0, new Vector3(-40, 0, -MapSize / 2 + 12));
			int creditsBeforeAir = Credits; Credits = 99999;
			for (int i = 0; i < AirportCapacity; i++) TrainAircraft(airport, UnitKind.F35);
			TrainAircraft(airport, UnitKind.F22);
			if (airport.AirQueue.Count != AirportCapacity || Credits != 99999 - AirportCapacity * Cost(UnitKind.F35)) throw new Exception("Airport capacity");
			airport.AirRemaining = 0; TickAirports(.01f);
			var jet = Entities.Last(e => e.IsAircraft);
			if (jet.Home != airport || jet.Pad != PadPosition(airport, 0) || AirportOccupancy(airport) != AirportCapacity) throw new Exception("Fighter roll-out");
			// Fighter missiles: F-35 x2 and F-22 x4 an Abrams shot, 10 m and 8 m reach, 6 and 4 carried.
			var abramsGun = AbramsScene.Instantiate<CombatEntity>(); var raptor = F22Scene.Instantiate<CombatEntity>();
			bool fighterStats = jet.Kind == UnitKind.F35 && jet.Damage == 2 * abramsGun.Damage && jet.Range == 10 && jet.MissileCapacity == 6 && jet.Missiles == 6
				&& raptor.Damage == 4 * abramsGun.Damage && raptor.Range == 8 && raptor.MissileCapacity == 4;
			abramsGun.Free(); raptor.Free();
			if (!fighterStats) throw new Exception("Fighter missile stats");
			var prey = Spawn(UnitKind.Humvee, 1, jet.Position + new Vector3(0, 0, 8));
			int missilesBefore = GetChildren().OfType<Missile>().Count();
			for (int i = 0; i < 6; i++) jet.Fire(prey);
			if (GetChildren().OfType<Missile>().Count() != missilesBefore + 6 || !jet.OutOfMissiles || jet.Target != null || !jet.Moving || jet.Destination != jet.Pad)
				throw new Exception("Fighter out of missiles returns to rearm");
			foreach (var spent in GetChildren().OfType<Missile>()) spent.QueueFree();
			Entities.Remove(prey); prey.QueueFree();
			airport.AirQueue.Clear(); Credits = creditsBeforeAir;
			Entities.Remove(jet); jet.QueueFree(); Entities.Remove(airport); airport.QueueFree();
			int creditsBeforeTower = Credits; Credits = 99999;
			if (!StartConstruction(truck, UnitKind.DefenseTower) || Credits != 99999 - DefenseTowerCost) throw new Exception("Tower construction");
			truck.BuildRemaining = 0; truck.BuildReady = true;
			var towerSpot = truck.Position + new Vector3(0, 0, 10);
			var abramsReach = AbramsScene.Instantiate<CombatEntity>();
			bool sameReach = truck.BuildRange == DefenseTowerRange;
			abramsReach.Free();
			if (!sameReach) throw new Exception("Truck build range");
			if (!BeginPlacement(truck) || PlaceBuilding(truck.Position + new Vector3(0, 0, truck.BuildRange + 2)) || !Status.StartsWith("Acerca el Truck")) throw new Exception("Build beyond truck range");
			if (!PlaceBuilding(towerSpot)) throw new Exception($"Tower placement: {Status}");
			var tower = Entities.Last(e => e.Kind == UnitKind.DefenseTower);
			var abramsTemplate = AbramsScene.Instantiate<CombatEntity>();
			bool towerStats = tower.IsBuilding && tower.Range == DefenseTowerRange && tower.Damage > 0;
			float abramsShot = abramsTemplate.Damage;
			abramsTemplate.Free();
			if (!towerStats) throw new Exception("Tower stats");
			Entities.Remove(tower); tower.QueueFree();
			// Missile tower: built like the others; each missile deals three Abrams shots, on impact only.
			if (!StartConstruction(truck, UnitKind.MissileTower) || Credits != 99999 - DefenseTowerCost - MissileTowerCost) throw new Exception("Missile tower construction");
			truck.BuildRemaining = 0; truck.BuildReady = true;
			if (!BeginPlacement(truck) || !PlaceBuilding(towerSpot)) throw new Exception($"Missile tower placement: {Status}");
			var launcher = Entities.Last(e => e.Kind == UnitKind.MissileTower);
			if (!launcher.IsBuilding || launcher.Damage != 3 * abramsShot || launcher.Range != MissileTowerRange || Missile.TrailLength != 5) throw new Exception("Missile tower stats");
			var mark = Spawn(UnitKind.Abrams, 1, launcher.Position + new Vector3(0, 0, 10));
			Shoot(launcher, mark);
			var missile = GetChildren().OfType<Missile>().LastOrDefault();
			if (missile == null || mark.Health != mark.MaxHealth) throw new Exception("Missile launch");
			MissileImpact(missile);
			if (mark.Health != mark.MaxHealth - 3 * abramsShot) throw new Exception("Missile damage");
			missile.QueueFree(); Entities.Remove(mark); mark.QueueFree();
			// Workshop: built like the others. A damaged vehicle stopped on its platform is repaired; there,
			// and only there, it can be fitted with one paid upgrade, which then fires by itself.
			int beforeShop = Credits;
			if (!StartConstruction(truck, UnitKind.Workshop) || Credits != beforeShop - WorkshopCost) throw new Exception("Workshop construction");
			truck.BuildRemaining = 0; truck.BuildReady = true;
			if (!BeginPlacement(truck) || !PlaceBuilding(truck.Position + new Vector3(6, 0, -9))) throw new Exception($"Workshop placement: {Status}");
			var shop = Entities.Last(e => e.Kind == UnitKind.Workshop);
			var patient = Spawn(UnitKind.Abrams, 0, shop.Position + new Vector3(5, 0, 0));
			if (VehicleOnPad(shop) != null || BuyUpgrade(patient, VehicleUpgrade.MachineGun) || patient.Upgrade != VehicleUpgrade.None) throw new Exception("Upgrade off the platform");
			patient.Position = shop.Position + new Vector3(.3f, 0, 0);
			patient.Health = patient.MaxHealth / 2;
			TickWorkshops(1);
			if (!Mathf.IsEqualApprox(patient.Health, patient.MaxHealth * (.5f + RepairShare))) throw new Exception("Workshop repair");
			SetSelection(new[] { shop });
			if (SelectedWorkshopVehicle != patient) throw new Exception("Workshop menu vehicle");
			int beforeUpgrade = Credits;
			if (!BuyUpgrade(patient, VehicleUpgrade.MachineGun) || Credits != beforeUpgrade - MachineGunCost || patient.GetNodeOrNull("Body/Upgrade") == null) throw new Exception("Machine gun upgrade");
			if (BuyUpgrade(patient, VehicleUpgrade.MissileLauncher) || Credits != beforeUpgrade - MachineGunCost || patient.Upgrade != VehicleUpgrade.MachineGun) throw new Exception("Second upgrade");
			var foe = Spawn(UnitKind.Humvee, 1, shop.Position + new Vector3(0, 0, 6));
			FireUpgrade(patient, foe);
			if (foe.Health != foe.MaxHealth - CombatEntity.UpgradeDamage(VehicleUpgrade.MachineGun)) throw new Exception("Machine gun damage");
			// An unarmed truck parked on the platform (nearer the centre) gets the missile turret instead.
			var hauler = Spawn(UnitKind.Truck, 0, shop.Position);
			if (VehicleOnPad(shop) != hauler || !BuyUpgrade(hauler, VehicleUpgrade.MissileLauncher)) throw new Exception("Missile turret upgrade");
			float foeHealth = foe.Health;
			FireUpgrade(hauler, foe);
			var turretMissile = GetChildren().OfType<Missile>().Last();
			if (turretMissile.Source != hauler || foe.Health != foeHealth) throw new Exception("Missile turret launch");
			MissileImpact(turretMissile);
			if (foe.Health != foeHealth - CombatEntity.UpgradeDamage(VehicleUpgrade.MissileLauncher)) throw new Exception("Missile turret damage");
			SetSelection(Array.Empty<CombatEntity>());
			foreach (var spent in GetChildren().OfType<Missile>()) spent.QueueFree();
			foreach (var extra in new[] { patient, hauler, foe, shop }) { Entities.Remove(extra); extra.QueueFree(); }
			Entities.Remove(launcher); launcher.QueueFree(); Credits = creditsBeforeTower;
			Entities.Remove(truck); truck.QueueFree();
			// Scenery blocks vehicles: there are obstacles, a spot on one is moved off it, and a route
			// across a rock goes around it instead of through it.
			if (Obstacles.Count == 0 || Nav == null) throw new Exception("Map obstacles");
			// Camera tilt: clamped to its range, and at both ends, zoomed fully out, the bottom edge of the
			// view starts above the ground and the centre of the screen still points at the rig on the ground.
			float startElevation = Elevation, startSize = Camera.Size;
			Camera.Size = 90;
			foreach (float tilt in new[] { 0f, 200f })
			{
				SetElevation(tilt);
				var view = GetViewport().GetVisibleRect().Size;
				var aimed = GroundPoint(view / 2);
				var rig = _cameraRig.GlobalPosition;
				if (Elevation != (tilt < 1 ? MinElevation : MaxElevation) || Camera.ProjectRayOrigin(new(view.X / 2, view.Y)).Y <= 0
					|| new Vector2(aimed.X - rig.X, aimed.Z - rig.Z).Length() > .5f)
					throw new Exception($"Camera tilt {tilt}");
			}
			Camera.Size = startSize; SetElevation(startElevation);
			var rock = Obstacles.Where(o => o.Radius > 1 && Mathf.Abs(o.Center.X) < MapSize / 2 - 20 && Mathf.Abs(o.Center.Z) < MapSize / 2 - 20)
				.OrderBy(o => o.Center.DistanceTo(PlayerBase.Position)).First();
			var freed = FreeSpot(rock.Center, 1.5f);
			if (Obstacles.Any(o => o.Center.DistanceTo(freed) < o.Radius + 1.5f)) throw new Exception("Free spot on obstacle");
			var routeStart = FreeSpot(rock.Center - new Vector3(rock.Radius + 4, 0, 0), 1.5f);
			var routeEnd = FreeSpot(rock.Center + new Vector3(rock.Radius + 4, 0, 0), 1.5f);
			var route = Nav.FindPath(routeStart, routeEnd);
			if (Nav.Clear(routeStart, routeEnd) || route == null || route.Prepend(routeStart).Zip(route).Any(leg => !Nav.Clear(leg.First, leg.Second)))
				throw new Exception("Route around obstacle");
			var friendly = Entities.First(e => e.Team == 0 && e.Kind == UnitKind.Abrams);
			var enemy = Spawn(UnitKind.Humvee, 1, friendly.Position + new Vector3(3, 0, 0));
			IssueOrder(enemy.Position, false);
			if (enemy.HasNode("AttackClick")) throw new Exception("Attack marker without selection");
			SetSelection(new[] { friendly });
			IssueOrder(enemy.Position, false);
			var click = enemy.GetNodeOrNull<AttackClick>("AttackClick");
			if (click == null || friendly.Target != enemy) throw new Exception("Single-unit attack feedback");
			SetSelection(Entities.Where(e => e.Team == 0 && !e.IsBuilding));
			IssueOrder(enemy.Position, false);
			if (enemy.GetNodeOrNull<AttackClick>("AttackClick") != click || Selection.Any(e => e.Target != enemy))
				throw new Exception("Group attack / repeated click feedback");
			Shoot(friendly, enemy);
			if (enemy.Health >= enemy.MaxHealth) throw new Exception("Combat damage");
			int creditsBeforeKill = Credits;
			enemy.TakeDamage(999);
			if (Entities.Contains(enemy)) throw new Exception("Death cleanup");
			if (Credits != creditsBeforeKill + Cost(UnitKind.Humvee) / 10) throw new Exception("Kill bounty");
			var rallyEnemy = Spawn(UnitKind.Humvee, 1, PlayerBase.Position + new Vector3(30, 0, -30));
			SetSelection(new[] { PlayerBase });
			SetRally(rallyEnemy.Position);
			var rallied = RollOut(UnitKind.Abrams);
			if (PlayerBase.RallyTarget != rallyEnemy || rallied.Target != rallyEnemy) throw new Exception("Rally attack");
			var rallyTruck = RollOut(UnitKind.Truck);
			if (rallyTruck.Target != null || rallyTruck.Destination != PlayerBase.Rally) throw new Exception("Rally truck");
			SetRally(PlayerBase.Position + new Vector3(10, 0, -20));
			var rallyGround = RollOut(UnitKind.Humvee);
			if (PlayerBase.RallyTarget != null || rallyGround.Target != null || rallyGround.Destination != PlayerBase.Rally) throw new Exception("Rally point");
			SetRally(PlayerBase.Position);
			if (PlayerBase.Rally != null) throw new Exception("Rally clear");
			foreach (var extra in new[] { rallied, rallyTruck, rallyGround, rallyEnemy }) { Entities.Remove(extra); extra.QueueFree(); }
			SetSelection(Entities.Where(e => e.Team == 0 && !e.IsBuilding));
			IssueOrder(PlayerBase.Position + new Vector3(24, 0, -8), false);
			LaunchWave();
			if (Wave != 1) throw new Exception("Enemy waves");
			EnemyBase.TakeDamage(99999);
			if (!Ended || !Status.Contains("VICTORIA")) throw new Exception("Victory");
			Ended = false; NextWave = 999;
			GD.Print("SMOKE: initial assertions passed");
		}
		catch (Exception error) { GD.PushError("SMOKE FAIL: " + error); GetTree().Quit(1); }
	}
}
