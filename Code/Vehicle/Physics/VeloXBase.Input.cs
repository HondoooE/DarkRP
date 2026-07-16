namespace VeloX;

/// <summary>
/// Wheeled-vehicle-specific input data.
/// These are plain values set by the gameplay layer — the physics
/// framework only reads them.
/// </summary>
public abstract partial class VeloXBase
{
	public bool CanInputSwapping { get; set; } = true;
	public bool IsInputSwapped => CanInputSwapping && Transmission.Gear < 0;

	/// <summary>
	/// True when the vehicle is moving backward and the player is pressing
	/// throttle (W) — in that case W should brake, not accelerate the engine.
	/// Only activates when there is actual throttle input to avoid interfering
	/// with natural deceleration when all keys are released.
	/// Only active in forward gears (not in neutral) so that releasing R and
	/// pressing W in neutral correctly selects D instead of being eaten by the swap.
	/// </summary>
	private bool ShouldCounterSwap => !IsInputSwapped && CanInputSwapping && Transmission.Gear > 0 && ForwardSpeed < -30f && Throttle > 0f;

	public bool IsShiftingDown { get; set; }
	public bool IsShiftingUp { get; set; }
	public float IsClutching { get; set; }

	/// <summary>
	/// When true, speed-sensitive steering reduction is disabled (e.g. during drifting).
	/// </summary>
	public bool FullSteer { get; set; }

	public float SwappedThrottle => (IsInputSwapped || ShouldCounterSwap) ? Brakes : Throttle;
	public float SwappedBrakes => (IsInputSwapped || ShouldCounterSwap) ? Throttle : Brakes;

	public override void ResetInput()
	{
		base.ResetInput();

		IsClutching = 0;
		IsShiftingUp = false;
		IsShiftingDown = false;
		FullSteer = false;
	}
}
