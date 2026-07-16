using Sandbox;
using System;
using System.Collections.Generic;
using System.Linq;

namespace VeloX;

/// <summary>
/// Abstract base for all wheeled vehicles in the VeloX physics framework.
/// Extends <see cref="VehicleController"/> with grip, caster, steering angle,
/// and an engine ignition hook. Manages the wheel list, drivetrain, and
/// electronic aids through its partial files.
/// Any <see cref="VehicleElectronicAid"/> component attached to the vehicle
/// hierarchy is automatically discovered and evaluated each frame.
/// </summary>
public abstract partial class VeloXBase : VehicleController
{
	protected override void OnAwake()
	{
		base.OnAwake();
		DiscoverAids();
	}

	protected override void OnEngineIgnitionChange( bool oldvalue, bool newvalue )
	{
		if ( newvalue )
			Engine?.StartEngine();
		else
			Engine?.StopEngine();
	}

	[Property, Range( -0.1f, 0.1f )] public float GripOffset { get; set; }
	[Property, Feature( "Steer" )] public virtual float Caster { get; set; }
	[Property, Feature( "Steer" )] public virtual float CasterOffset { get; set; } = 0;

	// Interpolated across the network so remote players see smooth movement
	[Sync( SyncFlags.Interpolate )] public Angles SteerAngle { get; set; }

	// ── Electronic aids (auto-discovered) ────────────────────────────────

	/// <summary>All electronic aids attached to this vehicle, discovered on awake.</summary>
	public IReadOnlyList<VehicleElectronicAid> ElectronicAids => _electronicAids;
	private List<VehicleElectronicAid> _electronicAids = new();

	/// <summary>Find a specific aid by type (for HUD or external queries).</summary>
	public T GetAid<T>() where T : VehicleElectronicAid
		=> _electronicAids.OfType<T>().FirstOrDefault();

	private void DiscoverAids()
	{
		_electronicAids.Clear();
		_electronicAids.AddRange( Components.GetAll<VehicleElectronicAid>( FindMode.EverythingInSelfAndDescendants ) );
	}

	/// <summary>Evaluates every discovered electronic aid. Called after wheel torques are set.</summary>
	protected void EvaluateElectronicAids()
	{
		for ( int i = 0; i < _electronicAids.Count; i++ )
			_electronicAids[i].Evaluate();
	}
}
