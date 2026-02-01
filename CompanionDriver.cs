using System;
using GTA;
using GTA.Math;
using GTA.Native;
using NativeUI;

public class CompanionDriverScript : Script
{
    private readonly MenuPool _menuPool;
    private readonly UIMenu _rootMenu;

    private Ped _companion;
    private Vehicle _assignedVehicle;
    private bool _drivingToWaypoint;
    private const int DrivingStyleFollowTraffic = 786603;

    public CompanionDriverScript()
    {
        Interval = 0;
        Tick += OnTick;
        Aborted += OnAbort;
        KeyDown += OnKeyDown;

        _menuPool = new MenuPool();
        _rootMenu = new UIMenu("Companion Driver", "CONTROL PANEL");
        _menuPool.Add(_rootMenu);

        BuildMenu();
    }

    private void BuildMenu()
    {
        var spawnItem = new UIMenuItem("Spawn Companion Driver", "Spawn or revive your designated driver.");
        spawnItem.Activated += (_, __) => SpawnCompanion();
        _rootMenu.AddItem(spawnItem);

        var assignItem = new UIMenuItem("Assign To Driver Seat", "Move the companion into the driver's seat of your vehicle.");
        assignItem.Activated += (_, __) => AssignCompanionToDriverSeat();
        _rootMenu.AddItem(assignItem);

        var driveWaypointItem = new UIMenuItem("Drive To Waypoint", "Task the companion to drive to the active waypoint.");
        driveWaypointItem.Activated += (_, __) => DriveToWaypoint();
        _rootMenu.AddItem(driveWaypointItem);

        var stopItem = new UIMenuItem("Stop Driving", "Clear the current driving task.");
        stopItem.Activated += (_, __) => StopDriving();
        _rootMenu.AddItem(stopItem);

        var dismissItem = new UIMenuItem("Dismiss Companion", "Dismiss the companion and clean up entities.");
        dismissItem.Activated += (_, __) => DismissCompanion();
        _rootMenu.AddItem(dismissItem);

        _rootMenu.RefreshIndex();
    }

    private void OnTick(object sender, EventArgs e)
    {
        _menuPool.ProcessMenus();
        ValidateCompanion();

        if (_drivingToWaypoint && (_companion == null || !_companion.Exists() || !_companion.IsInVehicle()))
        {
            _drivingToWaypoint = false;
        }
    }

    private void OnKeyDown(object sender, GTA.KeyEventArgs e)
    {
        if (e.KeyCode == System.Windows.Forms.Keys.F10)
        {
            _rootMenu.Visible = !_rootMenu.Visible;
        }
    }

    private void OnAbort(object sender, EventArgs e)
    {
        DismissCompanion();
        _menuPool.CloseAllMenus();
    }

    private void SpawnCompanion()
    {
        if (_companion != null && _companion.Exists())
        {
            _companion.Health = _companion.MaxHealth;
            _companion.Armor = _companion.MaxArmor;
            return;
        }

        var spawnPos = Game.Player.Character.Position + Game.Player.Character.ForwardVector * 2f;
        var pedModel = new Model(PedHash.Michael);

        if (!pedModel.IsLoaded)
        {
            pedModel.Request(1000);
        }

        if (!pedModel.IsInCdImage || !pedModel.IsValid)
        {
            GTA.UI.Notification.Show("~r~Failed to load companion model.");
            return;
        }

        _companion = World.CreatePed(pedModel, spawnPos);
        if (_companion == null || !_companion.Exists())
        {
            GTA.UI.Notification.Show("~r~Failed to spawn companion.");
            return;
        }

        _companion.MaxHealth = 400;
        _companion.Health = 400;
        _companion.RelationshipGroup = Game.Player.Character.RelationshipGroup;
        _companion.CanRagdoll = false;
        _companion.IsInvincible = false;
        _companion.BlockPermanentEvents = true;
        _companion.Task.StandStill(1000);
        _companion.AddBlip();
        _companion.CurrentBlip.Sprite = BlipSprite.Friend;
        _companion.CurrentBlip.Name = "Companion Driver";
    }

    private void AssignCompanionToDriverSeat()
    {
        if (!EnsureCompanion()) return;

        var player = Game.Player.Character;
        var vehicle = player.CurrentVehicle ?? _assignedVehicle;

        if (vehicle == null || !vehicle.Exists())
        {
            vehicle = FindNearbyVehicle();
        }

        if (vehicle == null || !vehicle.Exists())
        {
            GTA.UI.Notification.Show("~r~No suitable vehicle found.");
            return;
        }

        _assignedVehicle = vehicle;
        if (!_companion.IsInVehicle(vehicle))
        {
            if (vehicle.Driver != null && vehicle.Driver.Exists() && vehicle.Driver != _companion)
            {
                vehicle.Driver.Task.LeaveVehicle();
            }

            _companion.Task.WarpIntoVehicle(vehicle, VehicleSeat.Driver);
        }

        if (player.CurrentVehicle == vehicle && vehicle.GetPedOnSeat(VehicleSeat.Passenger) != player)
        {
            player.Task.WarpIntoVehicle(vehicle, VehicleSeat.Passenger);
        }

        GTA.UI.Notification.Show("~g~Companion assigned as driver.");
    }

    private void DriveToWaypoint()
    {
        if (!EnsureCompanion()) return;
        if (!Game.IsWaypointActive)
        {
            GTA.UI.Notification.Show("~r~Set a waypoint first.");
            return;
        }

        AssignCompanionToDriverSeat();

        if (_assignedVehicle == null || !_assignedVehicle.Exists() || !_companion.IsInVehicle(_assignedVehicle))
        {
            GTA.UI.Notification.Show("~r~Companion is not in a vehicle.");
            return;
        }

        var waypoint = World.GetWaypointPosition();
        var destination = new Vector3(waypoint.X, waypoint.Y, World.GetGroundHeight(waypoint));

        Function.Call(Hash.TASK_VEHICLE_DRIVE_TO_COORD_LONGRANGE,
            _companion.Handle,
            _assignedVehicle.Handle,
            destination.X,
            destination.Y,
            destination.Z,
            20f,
            DrivingStyleFollowTraffic,
            5f);

        _drivingToWaypoint = true;
        GTA.UI.Notification.Show("~b~Driving to waypoint.");
    }

    private void StopDriving()
    {
        if (!EnsureCompanion()) return;
        _companion.Task.ClearAll();
        if (_assignedVehicle != null && _assignedVehicle.Exists())
        {
            Function.Call(Hash.TASK_VEHICLE_TEMP_ACTION, _companion.Handle, _assignedVehicle.Handle, 27, 1000);
        }

        _drivingToWaypoint = false;
        GTA.UI.Notification.Show("~y~Driving task cleared.");
    }

    private void DismissCompanion()
    {
        if (_companion != null)
        {
            if (_companion.Exists())
            {
                _companion.Delete();
            }
            _companion = null;
        }

        if (_assignedVehicle != null && _assignedVehicle.Exists() && _assignedVehicle.Driver != null && !_assignedVehicle.Driver.Exists())
        {
            _assignedVehicle.Delete();
        }

        _assignedVehicle = null;
        _drivingToWaypoint = false;
    }

    private void ValidateCompanion()
    {
        if (_companion == null) return;
        if (!_companion.Exists() || _companion.IsDead)
        {
            DismissCompanion();
        }
    }

    private bool EnsureCompanion()
    {
        if (_companion != null && _companion.Exists())
        {
            return true;
        }

        GTA.UI.Notification.Show("~r~Spawn your companion first.");
        return false;
    }

    private Vehicle FindNearbyVehicle()
    {
        var player = Game.Player.Character;
        Vehicle bestVehicle = null;
        var shortest = float.MaxValue;

        foreach (var vehicle in World.GetNearbyVehicles(player, 30f))
        {
            if (!vehicle.Exists() || vehicle.IsDead) continue;
            if (vehicle.PassengerCapacity < 1) continue;

            var distance = vehicle.Position.DistanceTo(player.Position);
            if (distance < shortest)
            {
                shortest = distance;
                bestVehicle = vehicle;
            }
        }

        return bestVehicle;
    }
}
