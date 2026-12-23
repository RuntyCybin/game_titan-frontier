using Godot;
using System.Linq;

namespace Cybin;

public partial class BattleHud : Control
{
    public Battlefield Battle = null!;
    private Label _resources = null!, _wave = null!, _selection = null!, _status = null!, _queue = null!;
    private PanelContainer _modal = null!, _controls = null!;
    private Label _modalTitle = null!;
    private Button _resume = null!;
    private Control _map = null!, _power = null!;
    private Label _powerText = null!;
    private PanelContainer _build = null!;
    private Label _buildHint = null!, _trainHint = null!;
    private HBoxContainer _trainButtons = null!, _airButtons = null!;
    // Workshop menu: repair state of the vehicle on the platform and its upgrade buttons.
    private PanelContainer _workshop = null!;
    private Label _workshopTitle = null!, _workshopState = null!;
    private readonly VehicleUpgrade[] _upgrades = { VehicleUpgrade.MachineGun, VehicleUpgrade.MissileLauncher };
    private readonly Button[] _upgradeButtons = new Button[2];
    private readonly UnitKind[] _buildKinds = { UnitKind.Extractor, UnitKind.Headquarters, UnitKind.PowerPlant, UnitKind.Airport, UnitKind.DefenseTower, UnitKind.MissileTower, UnitKind.Workshop };
    private readonly Label[] _ready = new Label[7];
    private readonly Button[] _buildButtons = new Button[7];
    private readonly Color _muted = new("93a7b3");

    public override void _Ready()
    {
        ProcessMode = ProcessModeEnum.Always;
        SetAnchorsAndOffsetsPreset(LayoutPreset.FullRect); MouseFilter = MouseFilterEnum.Ignore;
        var top = Panel(new(0, 0), new(1, 0), new(18, 18, -18, 86));
        var row = new HBoxContainer(); row.AddThemeConstantOverride("separation", 32); top.AddChild(row);
        var brand = new VBoxContainer(); row.AddChild(brand);
        Text(brand, "C Y B I N  / /  R T S", 22, Visuals.Cyan);
        Text(brand, Battle.MapTitle + "     /     ESCARAMUZA", 11, _muted);
        var spacer = new Control { SizeFlagsHorizontal = SizeFlags.ExpandFill }; row.AddChild(spacer);
        _resources = Text(row, "", 20, Visuals.Cyan);
        _wave = Text(row, "", 16, new("ffcc83"));
        var help = Button(row, "?  CONTROLES", "Mostrar u ocultar la descripción de los controles", () => _controls.Visible = !_controls.Visible); help.CustomMinimumSize = new(130, 36);
        var pause = Button(row, "II  PAUSA", "Esc", TogglePause); pause.CustomMinimumSize = new(110, 36);

        // Semi-transparent controls cheat sheet, toggled by the button in the top bar; never blocks clicks.
        _controls = Panel(new(1, 0), new(1, 0), new(-480, 101, -118, 300));
        _controls.GrowHorizontal = GrowDirection.Begin;
        _controls.AddThemeStyleboxOverride("panel", Style(new(0.063f, 0.114f, 0.161f, 0.62f), new(0.204f, 0.286f, 0.322f, 0.8f), 14));
        _controls.MouseFilter = MouseFilterEnum.Ignore;
        var controlsColumn = new VBoxContainer(); _controls.AddChild(controlsColumn);
        Text(controlsColumn, "CONTROLES", 12, Visuals.Cyan);
        Text(controlsColumn, "Arrastrar: seleccionar · Mayús: añadir\nClic derecho: mover / atacar\nCentro de mando + clic derecho: punto de reunión\nF: avanzar atacando · X: detener\nWASD: cámara · Rueda: zoom · Botón central: girar / inclinar\nTab: ejército · Espacio: base · RePág / AvPág: inclinar\nCtrl + 1–5: guardar grupo · 1–5: recuperar", 13, Colors.White);
        _controls.Visible = false;

        var objective = Panel(new(0, 0), new(0, 0), new(18, 101, 368, 170));
        var objectives = new VBoxContainer(); objective.AddChild(objectives);
        Text(objectives, "01  /  ROMPER EL FRENTE", 15, Colors.White);
        Text(objectives, Battle.ObjectiveText, 13, _muted);

        var bottom = Panel(new(0, 1), new(1, 1), new(18, -164, -18, -18), 8);
        bottom.GrowVertical = GrowDirection.Begin;
        var columns = new HBoxContainer(); columns.AddThemeConstantOverride("separation", 22); bottom.AddChild(columns);
        _map = new Control { CustomMinimumSize = new(104, 104), MouseFilter = MouseFilterEnum.Stop };
        columns.AddChild(_map);
        _map.GuiInput += MapInput;
        _map.Draw += DrawMap;
        var info = new VBoxContainer { CustomMinimumSize = new(200, 0), SizeFlagsHorizontal = SizeFlags.ExpandFill }; columns.AddChild(info);
        Text(info, "CONTROL TÁCTICO", 12, Visuals.Cyan);
        _selection = Text(info, "", 17, Colors.White);
        var production = new VBoxContainer { CustomMinimumSize = new(510, 0) }; production.AddThemeConstantOverride("separation", 0); columns.AddChild(production);
        Text(production, "FABRICACIÓN / DESPLIEGUE", 12, Visuals.Cyan);
        var buttons = _trainButtons = new HBoxContainer(); production.AddChild(buttons);
        _trainHint = Text(production, "Selecciona un centro de mando para fabricar vehículos, o un aeropuerto para fabricar cazas.", 13, _muted);
        _trainHint.CustomMinimumSize = new(0, 70);
        TrainButton(buttons, UnitKind.Humvee, "[Q] HUMVEE\n300 · 4 s", "Vehículo ligero con ametralladora; rápido y barato.");
        TrainButton(buttons, UnitKind.Abrams, "[E] ABRAMS\n1000 · 7 s", "Blindado de primera línea.");
        TrainButton(buttons, UnitKind.Puma, "[T] PUMA\n600 · 5 s", "Vehículo de combate de infantería: ágil y económico.");
        TrainButton(buttons, UnitKind.Leopard, "[L] LEOPARD\n1500 · 8 s", "Carro de combate pesado con cañón de gran calibre.");
        TrainButton(buttons, UnitKind.Artillery, "[R] ARTILLERÍA\n2000 · 10 s", "Gran alcance y daño de área; frágil.");
        TrainButton(buttons, UnitKind.Truck, "[V] TRUCK\n800 · 6 s", "Constructor: selecciónalo para construir Extractores y Centros de mando.");
        _airButtons = new HBoxContainer(); production.AddChild(_airButtons); production.MoveChild(_airButtons, buttons.GetIndex() + 1);
        TrainButton(_airButtons, UnitKind.F35, "F-35\n2500 · 12 s", "Caza polivalente: 6 misiles de 50 de daño, alcance 10 m. Vuelve al aeropuerto a recargar.", () => TrainAircraft(UnitKind.F35));
        TrainButton(_airButtons, UnitKind.F22, "F-22\n3500 · 15 s", "Caza de superioridad, el más rápido: 4 misiles de 100 de daño, alcance 8 m. Vuelve al aeropuerto a recargar.", () => TrainAircraft(UnitKind.F22));
        // Keep the column as wide as the buttons, so hiding them does not shift the panel.
        production.CustomMinimumSize = new(Mathf.Max(510, buttons.GetCombinedMinimumSize().X), 0);
        _queue = Text(production, "", 11, _muted);
        _status = Text(production, "", 12, new("ffcc83"));
        _status.AutowrapMode = TextServer.AutowrapMode.WordSmart;
        _status.CustomMinimumSize = new(490, 16);

        _build = Panel(new(1, 1), new(1, 1), new(-1168, -324, -18, -180));
        // Anchored to the right edge: if the buttons need more room, the panel grows to the left.
        _build.GrowHorizontal = GrowDirection.Begin;
        var buildColumn = new VBoxContainer(); _build.AddChild(buildColumn);
        _buildHint = Text(buildColumn, "CONSTRUCCIÓN / TRUCK", 12, Visuals.Cyan);
        var slots = new HBoxContainer(); slots.AddThemeConstantOverride("separation", 12); buildColumn.AddChild(slots);
        for (int i = 0; i < _buildKinds.Length; i++)
        {
            int slot = i;
            var column = new VBoxContainer(); slots.AddChild(column);
            _ready[i] = Text(column, "READY", 15, new("7dff9a")); _ready[i].HorizontalAlignment = HorizontalAlignment.Center;
            _buildButtons[i] = Button(column, "", "Pulsa para construir; cuando termine, pulsa READY y colócalo en el mapa.", () => BuildSlot(slot));
            _buildButtons[i].CustomMinimumSize = new(150, 62);
        }
        _build.Visible = false;

        // Above the truck panel when both are open (a truck on the platform), in its place otherwise.
        _workshop = Panel(new(1, 1), new(1, 1), new(-548, -298, -18, -180));
        _workshop.GrowHorizontal = GrowDirection.Begin;
        var workshopColumn = new VBoxContainer(); _workshop.AddChild(workshopColumn);
        var workshopHeader = new HBoxContainer(); workshopHeader.AddThemeConstantOverride("separation", 18); workshopColumn.AddChild(workshopHeader);
        _workshopTitle = Text(workshopHeader, "", 12, Visuals.Cyan);
        _workshopState = Text(workshopHeader, "", 12, new("7dff9a"));
        var upgradeRow = new HBoxContainer(); upgradeRow.AddThemeConstantOverride("separation", 12); workshopColumn.AddChild(upgradeRow);
        for (int i = 0; i < _upgrades.Length; i++)
        {
            var upgrade = _upgrades[i];
            string tip = upgrade == VehicleUpgrade.MachineGun
                ? "Torreta con metralleta en el techo: ráfagas rápidas contra el enemigo más cercano, también en marcha."
                : "Torreta lanzamisiles en el techo: misiles guiados con el doble de daño que un disparo del Abrams.";
            _upgradeButtons[i] = Button(upgradeRow, "", tip + " Un vehículo solo puede llevar una mejora.", () => BuyUpgrade(upgrade));
            _upgradeButtons[i].CustomMinimumSize = new(245, 62);
        }
        _workshop.Visible = false;

        var power = Panel(new(1, 0), new(1, 1), new(-102, 101, -18, -340));
        var powerColumn = new VBoxContainer(); powerColumn.AddThemeConstantOverride("separation", 8); power.AddChild(powerColumn);
        Text(powerColumn, "ENERGÍA", 11, Visuals.Cyan).HorizontalAlignment = HorizontalAlignment.Center;
        _power = new Control { SizeFlagsVertical = SizeFlags.ExpandFill, MouseFilter = MouseFilterEnum.Pass };
        powerColumn.AddChild(_power);
        _power.Draw += DrawPower;
        _powerText = Text(powerColumn, "", 14, Colors.White);
        _powerText.HorizontalAlignment = HorizontalAlignment.Center;

        _modal = Panel(new(.5f, .5f), new(.5f, .5f), new(-250, -165, 250, 165));
        var modalColumn = new VBoxContainer(); modalColumn.AddThemeConstantOverride("separation", 18); _modal.AddChild(modalColumn);
        _modalTitle = Text(modalColumn, "PAUSA TÁCTICA", 24, Visuals.Cyan);
        _modalTitle.HorizontalAlignment = HorizontalAlignment.Center;
        _resume = Button(modalColumn, "CONTINUAR", "Esc", TogglePause);
        Button(modalColumn, "REINICIAR ESCARAMUZA", "Nueva partida", () => { GetTree().Paused = false; GetTree().ReloadCurrentScene(); });
        Button(modalColumn, "VOLVER AL MENÚ", "Elegir otro mapa", ReturnToMenu);
        _modal.Visible = false;
    }

    private void TrainAircraft(UnitKind kind)
    {
        if (Battle.SelectedAirport is { } airport) Battle.TrainAircraft(airport, kind);
    }

    private string AirportQueueText(CombatEntity airport)
    {
        string hangar = $"HANGAR {Battle.AirportOccupancy(airport)}/{Battlefield.AirportCapacity}";
        return airport.AirQueue.Count == 0 ? $"{hangar}  /  Producción disponible"
            : $"{hangar}  /  EN PRODUCCIÓN {CombatEntity.NameOf(airport.AirQueue.Peek())} · {airport.AirRemaining:0.0}s · {airport.AirQueue.Count} en cola";
    }

    private void BuyUpgrade(VehicleUpgrade upgrade)
    {
        if (Battle.SelectedWorkshopVehicle is { } vehicle) Battle.BuyUpgrade(vehicle, upgrade);
    }

    private void UpdateWorkshop()
    {
        var vehicle = Battle.Ended ? null : Battle.SelectedWorkshopVehicle;
        _workshop.Visible = vehicle != null;
        if (vehicle == null) return;
        float bottom = _build.Visible ? -334 : -180;
        _workshop.OffsetBottom = bottom; _workshop.OffsetTop = bottom - 118;
        _workshopTitle.Text = $"TALLER  /  {vehicle.DisplayName}";
        float health = vehicle.Health / vehicle.MaxHealth * 100;
        _workshopState.Text = health < 100 ? $"REPARANDO · {Mathf.FloorToInt(health)} %" : "BLINDAJE AL 100 %";
        _workshopState.AddThemeColorOverride("font_color", health < 100 ? new("ffcc83") : new("7dff9a"));
        for (int i = 0; i < _upgrades.Length; i++)
        {
            var upgrade = _upgrades[i];
            bool fitted = vehicle.Upgrade == upgrade;
            _upgradeButtons[i].Disabled = vehicle.Upgrade != VehicleUpgrade.None;
            _upgradeButtons[i].Text = $"{CombatEntity.UpgradeName(upgrade)}\n"
                + (fitted ? "INSTALADA" : $"{Battlefield.UpgradeCost(upgrade)} monedas")
                + $"\n{CombatEntity.UpgradeDamage(upgrade):0} daño / {CombatEntity.UpgradeInterval(upgrade):0.#} s · {CombatEntity.UpgradeRange(upgrade):0} m";
        }
    }

    private CombatEntity? SelectedTruck() => Battle.Selection.FirstOrDefault(e => e.Kind == UnitKind.Truck && e.Alive);

    private void BuildSlot(int slot)
    {
        var truck = SelectedTruck();
        if (truck == null || Battle.Ended || Battle.Paused) return;
        var kind = _buildKinds[slot];
        if (truck.BuildKind == null) Battle.StartConstruction(truck, kind);
        else if (truck.BuildKind == kind && truck.BuildReady) Battle.BeginPlacement(truck);
    }

    public void ReturnToMenu()
    {
        GetTree().Paused = false;
        GetTree().ChangeSceneToFile("res://Scenes/UI/MainMenu.tscn");
    }

    private PanelContainer Panel(Vector2 anchorStart, Vector2 anchorEnd, Vector4 offsets, int padding = 14)
    {
        var panel = new PanelContainer { AnchorLeft = anchorStart.X, AnchorTop = anchorStart.Y, AnchorRight = anchorEnd.X, AnchorBottom = anchorEnd.Y, OffsetLeft = offsets.X, OffsetTop = offsets.Y, OffsetRight = offsets.Z, OffsetBottom = offsets.W };
        panel.AddThemeStyleboxOverride("panel", Style(new("101d29"), new("344952"), padding)); AddChild(panel); return panel;
    }

    private static StyleBoxFlat Style(Color background, Color border, int padding) => new()
    {
        BgColor = background, BorderColor = border, BorderWidthBottom = 1, BorderWidthTop = 1, BorderWidthLeft = 1, BorderWidthRight = 1,
        ContentMarginLeft = padding, ContentMarginRight = padding, ContentMarginTop = padding, ContentMarginBottom = padding,
        CornerRadiusTopLeft = 5, CornerRadiusTopRight = 5, CornerRadiusBottomLeft = 5, CornerRadiusBottomRight = 5
    };

    private static Label Text(Node parent, string value, int size, Color color)
    {
        var label = new Label { Text = value, MouseFilter = MouseFilterEnum.Ignore, VerticalAlignment = VerticalAlignment.Center };
        label.AddThemeFontSizeOverride("font_size", size); label.AddThemeColorOverride("font_color", color); parent.AddChild(label); return label;
    }

    private void TrainButton(Node parent, UnitKind kind, string caption, string tooltip, System.Action? pressed = null)
    {
        var button = Button(parent, caption, tooltip, pressed ?? (() => Battle.Train(kind)), 4);
        button.Icon = Thumbnail(kind);
        button.IconAlignment = HorizontalAlignment.Center;
        button.VerticalIconAlignment = VerticalAlignment.Top;
        button.CustomMinimumSize = new(104, 70);
    }

    // Renders the unit once, in its own small 3D world, so each production button shows what it builds.
    private Texture2D Thumbnail(UnitKind kind)
    {
        var viewport = new SubViewport { Size = new(60, 30), OwnWorld3D = true, TransparentBg = true, Msaa3D = Viewport.Msaa.Msaa4X, RenderTargetUpdateMode = SubViewport.UpdateMode.Once };
        AddChild(viewport);
        var environment = new Godot.Environment { AmbientLightSource = Godot.Environment.AmbientSource.Color, AmbientLightColor = new("8fa4ad"), AmbientLightEnergy = .6f };
        viewport.AddChild(new WorldEnvironment { Environment = environment });
        viewport.AddChild(new DirectionalLight3D { RotationDegrees = new(-50, 35, 0), LightEnergy = 1.2f });
        var unit = Battle.SceneFor(kind).Instantiate<CombatEntity>();
        viewport.AddChild(unit);
        Aabb? bounds = null;
        foreach (MeshInstance3D mesh in unit.GetNode("Body").FindChildren("*", "MeshInstance3D", true, false))
        {
            var box = mesh.GlobalTransform * mesh.GetAabb();
            bounds = bounds?.Merge(box) ?? box;
        }
        var center = bounds!.Value.GetCenter();
        float radius = bounds.Value.Size.Length() / 2;
        // Three-quarter view of the front (units face -Z), framed to the model's size.
        var camera = new Camera3D { Fov = 30, KeepAspect = Camera3D.KeepAspectEnum.Width, Current = true };
        viewport.AddChild(camera);
        camera.Position = center + new Vector3(.9f, .55f, -1).Normalized() * radius / Mathf.Sin(Mathf.DegToRad(15)) * .9f;
        camera.LookAt(center);
        return viewport.GetTexture();
    }

    private static Button Button(Node parent, string caption, string tooltip, System.Action pressed, int padding = 10)
    {
        var button = new Button { Text = caption, TooltipText = tooltip, FocusMode = FocusModeEnum.None, CustomMinimumSize = new(120, 58), MouseDefaultCursorShape = CursorShape.PointingHand };
        button.AddThemeFontSizeOverride("font_size", 12);
        button.AddThemeColorOverride("font_color", new Color("dcf4f2"));
        button.AddThemeStyleboxOverride("normal", Style(new("20333e"), new("395964"), padding));
        button.AddThemeStyleboxOverride("hover", Style(new("2b5059"), Visuals.Cyan, padding));
        button.AddThemeStyleboxOverride("pressed", Style(new("33666a"), Visuals.Cyan, padding));
        button.AddThemeStyleboxOverride("disabled", Style(new("182229"), new("2a3a42"), padding));
        button.AddThemeColorOverride("font_disabled_color", new Color("5f737c"));
        button.Pressed += pressed; parent.AddChild(button); return button;
    }

    public void TogglePause()
    {
        if (Battle.Ended) return;
        GetTree().Paused = !GetTree().Paused;
        Battle.Dragging = false;
    }

    public override void _Process(double delta)
    {
        _resources.Text = $"◈ {Battle.Credits:N0} monedas   +{Battle.Income}/s   ·   Reservas {Battle.TotalReserve:N0}";
        _wave.Text = $"OLEADA {Battle.Wave + 1:00}   /   {Mathf.CeilToInt(Battle.NextWave):00}s";
        _selection.Text = Battle.Selection.Count == 1 ? Battle.Selection[0] is { MissileCapacity: > 0 } jet ? $"{jet.DisplayName}  ·  MISILES {jet.Missiles}/{jet.MissileCapacity}"
            : Battle.Selection[0] is { Upgrade: not VehicleUpgrade.None } upgraded ? $"{upgraded.DisplayName}  ·  {CombatEntity.UpgradeName(upgraded.Upgrade)}" : Battle.Selection[0].DisplayName
            : $"{Battle.Selection.Count:00} UNIDADES SELECCIONADAS";
        _trainButtons.Visible = Battle.HeadquartersSelected;
        var airport = Battle.SelectedAirport;
        _airButtons.Visible = !_trainButtons.Visible && airport != null;
        _trainHint.Visible = !_trainButtons.Visible && !_airButtons.Visible;
        _queue.Text = _airButtons.Visible ? AirportQueueText(airport!) : Battle.Production.Count == 0 ? "COLA VACÍA  /  Producción disponible" : $"EN PRODUCCIÓN  /  {Battle.Production.Peek()} · {Battle.ProductionRemaining:0.0}s · {Battle.Production.Count}/8 en cola";
        _status.Text = Battle.BuildMode ? (Battle.PlaceTruck?.BuildKind == UnitKind.Extractor ? "COLOCAR EXTRACTOR: haz clic en un depósito. Esc cancela." : $"COLOCAR {Battlefield.BuildingName(Battle.PlaceTruck?.BuildKind ?? UnitKind.Headquarters)}: haz clic en el terreno. Esc cancela.") : Battle.Status;
        var truck = SelectedTruck();
        _build.Visible = truck != null && !Battle.Ended;
        if (truck != null)
            for (int i = 0; i < _buildKinds.Length; i++)
            {
                var kind = _buildKinds[i];
                bool mine = truck.BuildKind == kind, ready = mine && truck.BuildReady;
                string name = Battlefield.BuildingName(kind);
                _ready[i].Modulate = new Color(1, 1, 1, ready ? 1 : 0);
                _buildButtons[i].Disabled = truck.BuildKind != null && !mine;
                _buildButtons[i].Text = ready ? $"{name}\nCOLOCAR" : mine ? $"{name}\nEN OBRAS · {truck.BuildRemaining:0.0} s"
                    : $"{name}\n{Battlefield.Cost(kind)} · {Battlefield.BuildTime(kind):0} s\n"
                      + (kind == UnitKind.PowerPlant ? $"ENERGÍA +{Battlefield.PowerPerPlant} %" : $"ENERGÍA {Battlefield.PowerUse(kind)} %");
            }
        UpdateWorkshop();
        _modal.Visible = Battle.Paused || Battle.Ended;
        _modalTitle.Text = Battle.Ended ? (Battle.Won ? "SECTOR ASEGURADO · VICTORIA" : "DERROTA") : "PAUSA TÁCTICA";
        _resume.Visible = !Battle.Ended;
        QueueRedraw();
        _map.QueueRedraw();
        _powerText.Text = $"{Battle.PowerUsed + Battle.PowerReserved} %\nde {Battle.PowerCapacity} %";
        _power.TooltipText = $"En uso: {Battle.PowerUsed} %\nReservada por obras: {Battle.PowerReserved} %\nLibre: {Mathf.Max(0, Battle.PowerFree)} %";
        _power.QueueRedraw();
    }

    public override void _Input(InputEvent input)
    {
        if (Battle.Paused && input is InputEventKey key && key.Pressed && !key.Echo && key.Keycode == Key.Escape)
        {
            TogglePause(); GetViewport().SetInputAsHandled();
        }
    }

    public override void _Draw()
    {
        if (Battle.Camera == null || _map == null) return;
        foreach (var entity in Battle.Entities)
        {
            if (Battle.Camera.IsPositionBehind(entity.VisualCenter)) continue;
            if (!entity.Selected && entity.Health >= entity.MaxHealth) continue;
            Vector2 point = Battle.Camera.UnprojectPosition(entity.VisualCenter + new Vector3(0, entity.IsBuilding ? 6 : entity.IsAircraft ? 1.6f : 2.5f, 0));
            DrawRect(new(point - new Vector2(19, 3), new(38, 5)), new("0a151d"));
            DrawRect(new(point - new Vector2(18, 2), new(36 * entity.Health / entity.MaxHealth, 3)), entity.Team == 0 ? Visuals.Cyan : Visuals.Red);
        }
        foreach (var headquarters in Battle.Selection.Where(e => e.Kind == UnitKind.Headquarters && e.Alive && e.Rally != null))
        {
            var target = Battlefield.RallyTargetOf(headquarters);
            Vector3 end = target?.Position ?? headquarters.Rally!.Value;
            if (Battle.Camera.IsPositionBehind(headquarters.Position) || Battle.Camera.IsPositionBehind(end)) continue;
            DrawDashedLine(Battle.Camera.UnprojectPosition(headquarters.Position), Battle.Camera.UnprojectPosition(end), new Color(target != null ? Visuals.Red : Visuals.Cyan, .7f), 2, 10);
        }
        if (Battle.Entities.Count(e => e.Team == 0 && e.Kind == UnitKind.Headquarters) > 1 &&!Battle.Camera.IsPositionBehind(Battle.PlayerBase.Position))
        {
            Vector2 main = Battle.Camera.UnprojectPosition(Battle.PlayerBase.Position + new Vector3(0, 7.5f, 0));
            var font = GetThemeDefaultFont();
            var size = font.GetStringSize("★ PRINCIPAL", HorizontalAlignment.Left, -1, 13);
            DrawRect(new(main - new Vector2(size.X / 2 + 6, size.Y), size + new Vector2(12, 6)), new Color("0a151dcc"));
            DrawString(font, main - new Vector2(size.X / 2, 4), "★ PRINCIPAL", HorizontalAlignment.Left, -1, 13, Visuals.Cyan);
        }
        if (Battle.Dragging)
        {
            var rect = new Rect2(Battle.DragStart, Battle.DragEnd - Battle.DragStart).Abs();
            DrawRect(rect, new Color(.28f, .9f, .83f, .10f)); DrawRect(rect, Visuals.Cyan, false, 1);
        }
    }

    // Vertical, segmented power gauge: solid for buildings standing, translucent for those under construction.
    private void DrawPower()
    {
        var bar = new Rect2(new Vector2(_power.Size.X / 2 - 10, 0), new Vector2(20, _power.Size.Y));
        _power.DrawRect(bar, new("0a161d"));
        float used = Mathf.Min(1, Battle.PowerUsed / (float)Battle.PowerCapacity);
        float total = Mathf.Min(1, (Battle.PowerUsed + Battle.PowerReserved) / (float)Battle.PowerCapacity);
        Color color = total >= 1 ? Visuals.Red : total >= .8f ? new Color("ffcc83") : Visuals.Cyan;
        Rect2 Fill(float share) => new(bar.Position.X, bar.End.Y - bar.Size.Y * share, bar.Size.X, bar.Size.Y * share);
        _power.DrawRect(Fill(total), new Color(color, .35f));
        _power.DrawRect(Fill(used), color);
        int segments = Battle.PowerCapacity / 5;
        for (int i = 1; i < segments; i++)
        {
            float y = bar.End.Y - bar.Size.Y * i / segments;
            _power.DrawLine(new(bar.Position.X, y), new(bar.End.X, y), new("0a161d"), 2);
        }
        _power.DrawRect(bar, new("47616a"), false);
    }

    private void DrawMap()
    {
        Rect2 mapRect = new(Vector2.Zero, _map.Size);
        _map.DrawRect(mapRect, new("0a161d"));
        for (int i = 1; i < 4; i++)
        {
            _map.DrawLine(mapRect.Position + new Vector2(mapRect.Size.X * i / 4, 0), mapRect.Position + new Vector2(mapRect.Size.X * i / 4, mapRect.Size.Y), new("25373c"));
            _map.DrawLine(mapRect.Position + new Vector2(0, mapRect.Size.Y * i / 4), mapRect.Position + new Vector2(mapRect.Size.X, mapRect.Size.Y * i / 4), new("25373c"));
        }
        Vector2 ToMap(Vector3 p) => mapRect.Position + new Vector2((p.X + Battle.MapSize / 2) / Battle.MapSize * mapRect.Size.X, (p.Z + Battle.MapSize / 2) / Battle.MapSize * mapRect.Size.Y);
        foreach (var deposit in Battle.Deposits) _map.DrawCircle(ToMap(deposit), 3, Battle.DepositReserve[Battle.DepositIndex(deposit)] > 0 ? new("ffcc83") : new("4a4a4a"));
        foreach (var entity in Battle.Entities) _map.DrawCircle(ToMap(entity.Position), entity.IsBuilding ? 4 : 2, entity.Team == 0 ? Visuals.Cyan : Visuals.Red);
        var viewport = GetViewportRect().Size;
        var corners = new[] { new Vector2(0, 86), new Vector2(viewport.X, 86), new Vector2(viewport.X, viewport.Y - 224), new Vector2(0, viewport.Y - 224) };
        for (int i = 0; i < 4; i++)
        {
            Vector2 a = ToMap(Battle.GroundPoint(corners[i])).Clamp(mapRect.Position, mapRect.End);
            Vector2 b = ToMap(Battle.GroundPoint(corners[(i + 1) % 4])).Clamp(mapRect.Position, mapRect.End);
            _map.DrawLine(a, b, new Color(1, 1, 1, .6f));
        }
        _map.DrawRect(mapRect, new("47616a"), false);
    }

    private void MapInput(InputEvent input)
    {
        if (Battle.Paused || Battle.Ended) return;
        if (input is InputEventMouseButton mouse && mouse.Pressed)
        {
            var point = mouse.Position / _map.Size * Battle.MapSize - Vector2.One * (Battle.MapSize / 2);
            if (mouse.ButtonIndex == MouseButton.Left) Battle.CenterCamera(new(point.X, 0, point.Y));
            if (mouse.ButtonIndex == MouseButton.Right) Battle.IssueOrder(new(point.X, 0, point.Y), false);
            _map.AcceptEvent();
        }
    }
}
