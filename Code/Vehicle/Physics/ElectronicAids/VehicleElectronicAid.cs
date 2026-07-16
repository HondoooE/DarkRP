namespace VeloX;

/// <summary>
/// Base class for all electronic driving aids (ABS, TCS, ESC, etc.).
/// Each aid is a standalone <see cref="Component"/> that auto-discovers
/// its parent <see cref="VeloXBase"/> vehicle. The vehicle automatically
/// finds and evaluates all aids — adding a new aid only requires creating
/// a new subclass and attaching it to the vehicle GameObject.
/// </summary>
[Group( "VeloX/Electronic Aids" )]
public abstract class VehicleElectronicAid : Component
{
	/// <summary>Short name shown on the HUD indicator (e.g. "ABS", "TCS").</summary>
	[Property] public virtual string DisplayName => GetType().Name;

	/// <summary>
	/// Global override — lets the settings menu disable all instances of a
	/// specific aid type without touching individual components.
	/// Subclasses expose their own <c>GlobalEnabled</c> static.
	/// </summary>
	protected virtual bool IsGloballyEnabled => true;

	/// <summary>True during frames where the aid is actively modifying wheel forces.</summary>
	[Sync] public bool IsActive { get; protected set; }

	/// <summary>Resolved on awake — the vehicle this aid belongs to.</summary>
	protected VeloXBase Vehicle { get; private set; }

	protected override void OnAwake()
	{
		Vehicle = Components.Get<VeloXBase>( FindMode.EverythingInSelfAndAncestors );
	}

	/// <summary>
	/// Called once per physics frame by the vehicle.
	/// Implementations should set <see cref="IsActive"/> and modify
	/// wheel torques / forces as needed.
	/// </summary>
	public void Evaluate()
	{
		IsActive = false;

		if ( !Enabled || !IsGloballyEnabled || Vehicle is null )
			return;

		OnEvaluate();
	}

	protected abstract void OnEvaluate();
}
