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
	public const int DepositTotal = 100000, BaseIncome = 20, ExtractorRate = 60, ExtractorCost = 1000, HeadquartersCost = 5000, PowerPlantCost = 800, AirportCost = 3000, AirportCapacity = 5, DefenseTowerCost = 1200;
	// Same reach as the Abrams (Range in DefenseTower.tscn); used to draw the range while placing a tower.
	public const float DefenseTowerRange = 13;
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
	[Export] public PackedScene F35Scene { get; set; } = GD.Load<PackedScene>("res://Scenes/Units/F35.tscn");
	[Export] public PackedScene F22Scene { get; set; } = GD.Load<PackedScene>("res://Scenes/Units/F22.tscn");

	public PackedScene SceneFor(UnitKind kind) => kind switch
	{
		UnitKind.Humvee => HumveeScene, UnitKind.Abrams => AbramsScene,
		UnitKind.Artillery => ArtilleryScene, UnitKind.Puma => PumaScene, UnitKind.Leopard => LeopardScene, UnitKind.Truck => TruckScene, UnitKind.Headquarters => HeadquartersScene, UnitKind.PowerPlant => PowerPlantScene,
		UnitKind.Airport => AirportScene, UnitKind.F35 => F35Scene, UnitKind.F22 => F22Scene, UnitKind.DefenseTower => DefenseTowerScene,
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
		UpdateRallyMarker();
		if (BuildMode &&(PlaceTruck == null || !IsInstanceValid(PlaceTruck) || !PlaceTruck.Alive)) { BuildMode = false; PlaceTruck = null; }
		_buildPreview.Visible = BuildMode;
		if (BuildMode)
		{
			var ground = GroundPoint(GetViewport().GetMousePosition());
			bool extractor = PlaceTruck?.BuildKind == UnitKind.Extractor;
			var spot = extractor ? Deposits.OrderBy(p => p.DistanceSquaredTo(ground)).First() : new Vector3(ground.X, 0, ground.Z);
			// A tower shows its firing range while it is placed.
			bool tower = PlaceTruck?.BuildKind == UnitKind.DefenseTower;
			_buildPreview.Scale = extractor ? Vector3.One : tower ? Vector3.One * (DefenseTowerRange / 2.8f) : Vector3.One * 1.9f;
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
	public static int Cost(UnitKind kind) => kind switch { UnitKind.Humvee => 300, UnitKind.Abrams => 1000, UnitKind.Puma => 600, UnitKind.Leopard => 1500, UnitKind.Artillery => 2000, UnitKind.Truck => 800, UnitKind.Headquarters => HeadquartersCost, UnitKind.PowerPlant => PowerPlantCost, UnitKind.Airport => AirportCost, UnitKind.F35 => 2500, UnitKind.F22 => 3500, UnitKind.DefenseTower => DefenseTowerCost, _ => ExtractorCost };
	public static float BuildTime(UnitKind kind) => kind switch { UnitKind.Humvee => 4, UnitKind.Abrams => 7, UnitKind.Puma => 5, UnitKind.Leopard => 8, UnitKind.Truck => 6, UnitKind.Headquarters => 20, UnitKind.Extractor => 8, UnitKind.PowerPlant => 10, UnitKind.Airport => 15, UnitKind.F35 => 12, UnitKind.F22 => 15, _ => 10 };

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
	public static int PowerUse(UnitKind kind) => kind switch { UnitKind.Headquarters => 15, UnitKind.Airport => 10, UnitKind.Extractor => 5, UnitKind.DefenseTower => 5, _ => 0 };
	public int PowerUsed => Entities.Where(e => e.Team == 0 && e.Alive && e.IsBuilding).Sum(e => PowerUse(e.Kind));
	public int PowerReserved => Entities.Where(e => e.Team == 0 && e.Alive && e.BuildKind != null).Sum(e => PowerUse(e.BuildKind!.Value));
	public int PowerFree => PowerCapacity - PowerUsed - PowerReserved;

	// Starts a building on an idle truck: pays up front, then counts down like a unit in production.
	public bool StartConstruction(CombatEntity truck, UnitKind kind)
	{
		if (Ended || Paused || truck.Kind != UnitKind.Truck || !truck.Alive) return false;
		if (kind != UnitKind.Extractor && kind != UnitKind.Headquarters && kind != UnitKind.PowerPlant && kind != UnitKind.Airport && kind != UnitKind.DefenseTower) return false;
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
			if (PlaceTruck.Position.DistanceTo(spot) > 18) { Status = "Acerca el Truck a menos de 18 m del depósito."; return false; }
		}
		else
		{
			float limit = MapSize / 2 - 8;
			spot = new(position.X, 0, position.Z);
			if (Mathf.Abs(spot.X) > limit || Mathf.Abs(spot.Z) > limit) { Status = "Demasiado cerca del borde del mapa."; return false; }
			if (PlaceTruck.Position.DistanceTo(spot) > 30) { Status = "Acerca el Truck a menos de 30 m del lugar."; return false; }
			if (Entities.Any(e => e.Alive && e.IsBuilding && e.Position.DistanceTo(spot) < BuildingSpacing(kind, e.Kind))) { Status = "Hay otro edificio demasiado cerca."; return false; }
			if (Deposits.Any(d => d.DistanceTo(spot) < (kind == UnitKind.Airport ? 10 : 7))) { Status = "No se puede construir sobre un depósito."; return false; }
		}
		Spawn(kind, 0, spot);
		PlaceTruck.BuildKind = null; PlaceTruck.BuildReady = false; PlaceTruck.BuildRemaining = 0;
		PlaceTruck = null; BuildMode = false;
		Status = kind == UnitKind.Extractor ? $"Extractor operativo. +{ExtractorRate} monedas por segundo." : kind == UnitKind.PowerPlant ? $"Estación eléctrica operativa. +{PowerPerPlant} % de energía." : kind == UnitKind.DefenseTower ? "Torre defensora operativa: dispara sola a los enemigos a su alcance." : kind == UnitKind.Airport ? $"Aeropuerto operativo: selecciónalo para fabricar cazas (máximo {AirportCapacity})." : "Nuevo centro de mando operativo.";
		return true;
	}

	// Minimum distance between two building centres: the airport needs room for its runway, a tower is small.
	private static float BuildingSpacing(UnitKind a, UnitKind b) =>
		a == UnitKind.Airport || b == UnitKind.Airport ? 15 : a == UnitKind.DefenseTower || b == UnitKind.DefenseTower ? 7 : 11;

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
		Vector3 start = source.VisualCenter + new Vector3(0, source.IsBuilding ? 3 : source.IsAircraft ? .5f : 1.5f, 0);
		Vector3 impactSide = (source.Position - target.Position).Normalized();
		Vector3 end = target.VisualCenter + new Vector3(0, target.IsBuilding ? 1.8f : target.IsAircraft ? .5f : 1.1f, 0) + impactSide * target.Radius;
		var trace = Visuals.Box(this, new(source.Kind == UnitKind.Artillery ? .16f : .07f, .07f, start.DistanceTo(end)), (start + end) / 2, source.Team == 0 ? Visuals.Cyan : Visuals.Red, true);
		if (start.DistanceTo(end) > .01f) trace.LookAt(end);
		var tween = CreateTween(); tween.TweenInterval(.09); tween.TweenCallback(Callable.From(trace.QueueFree));
		_pixelImpactScene ??= GD.Load<PackedScene>("res://Scenes/Effects/PixelImpact.tscn");
		var impact = _pixelImpactScene.Instantiate<PixelImpact>();
		impact.Position = end;
		if (source.Kind == UnitKind.Artillery)
		{
			impact.Amount = 20;
			impact.InitialVelocityMax = 6;
			impact.ScaleAmountMin = .85f;
			impact.ScaleAmountMax = 1.7f;
		}
		// Keep the burst in the battlefield so a lethal hit cannot delete it with its target.
		AddChild(impact);
		if (source.Kind == UnitKind.Artillery)
		{
			foreach (var victim in Entities.ToArray())
				if (victim.Alive && victim.Team != source.Team && victim.Position.DistanceTo(target.Position) <= 3.5f) victim.TakeDamage(source.Damage);
		}
		else target.TakeDamage(source.Damage);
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
		Selection.Remove(entity); Entities.Remove(entity); _doorTweens.Remove(entity);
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
		// Hold the middle button and drag horizontally to orbit the camera 360 degrees.
		if (input is InputEventMouseButton middle && middle.ButtonIndex == MouseButton.Middle)
			_rotating = middle.Pressed && !Ended && !Paused;
		if (input is InputEventMouseMotion orbit && _rotating)
		{
			if (Ended || Paused) _rotating = false;
			else _cameraRig.RotateY(-orbit.Relative.X * .006f);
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
			{ _zoom = Mathf.Clamp(_zoom + (mouse.ButtonIndex == MouseButton.WheelUp ? -4 : 4), 26, 90); Camera.Size = _zoom; }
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

	public void IssueOrder(Vector3 position, bool attackMove)
	{
		if (Ended || Paused) return;
		var units = Selection.Where(e => e.Alive && e.Team == 0 && !e.IsBuilding).ToArray();
		if (units.Length == 0) return;
		var target = EnemyAt(position);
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
		Status = target != null ? "Objetivo fijado." : attackMove ? "Avanzando con ataque automático." : units.Length > 0 ? "Desplazamiento en columna." : "Cazas en vuelo.";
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
			unit.Destination = new(Mathf.Clamp(slot.X, -limit, limit), 0, Mathf.Clamp(slot.Z, -limit, limit));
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

	private void MarkGround(Vector3 position, Color color)
	{
		var marker = Visuals.Ring(this, 1, color); marker.Position = position + new Vector3(0, .12f, 0);
		var tween = CreateTween(); tween.TweenProperty(marker, "scale", Vector3.One * .1f, .6); tween.TweenCallback(Callable.From(marker.QueueFree));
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
			airport.AirQueue.Clear(); Credits = creditsBeforeAir;
			Entities.Remove(jet); jet.QueueFree(); Entities.Remove(airport); airport.QueueFree();
			int creditsBeforeTower = Credits; Credits = 99999;
			if (!StartConstruction(truck, UnitKind.DefenseTower) || Credits != 99999 - DefenseTowerCost) throw new Exception("Tower construction");
			truck.BuildRemaining = 0; truck.BuildReady = true;
			var towerSpot = truck.Position + new Vector3(0, 0, 10);
			if (!BeginPlacement(truck) || !PlaceBuilding(towerSpot)) throw new Exception($"Tower placement: {Status}");
			var tower = Entities.Last(e => e.Kind == UnitKind.DefenseTower);
			var abramsTemplate = AbramsScene.Instantiate<CombatEntity>();
			bool towerStats = tower.IsBuilding && tower.Range == abramsTemplate.Range && tower.Range == DefenseTowerRange && tower.Damage > 0;
			abramsTemplate.Free();
			if (!towerStats) throw new Exception("Tower stats");
			Entities.Remove(tower); tower.QueueFree(); Credits = creditsBeforeTower;
			Entities.Remove(truck); truck.QueueFree();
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
