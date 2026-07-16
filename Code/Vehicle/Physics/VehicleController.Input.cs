using Sandbox;
using System;

namespace VeloX;

/// <summary>
/// Input DATA properties for the physics controller.
/// These are plain values — the gameplay layer (Vehicle) is responsible
/// for reading devices and writing into them before each physics step.
/// </summary>
public abstract partial class VehicleController
{
	private float throttle;
	private float brakes;
	private float steerInput;
	private float handbrake;

	public bool AnyInput => Throttle > 0 || Brakes > 0;

	[Sync]
	public float VerticalInput
	{
		get => throttle - brakes;
		set
		{
			float clampedValue = Math.Clamp( value, -1, 1 );

			if ( value > 0 )
			{
				throttle = clampedValue;
				brakes = 0;
			}
			else
			{
				throttle = 0;
				brakes = -clampedValue;
			}
		}
	}

	/// <summary>
	///     Throttle axis.
	///     For combined throttle/brake input use 'VerticalInput' instead.
	/// </summary>
	[Sync( SyncFlags.Interpolate ), Range( 0, 1 ), Property, ReadOnly]
	public float Throttle
	{
		get => throttle;
		set => throttle = Math.Clamp( value, 0, 1 );
	}

	/// <summary>
	///     Brake axis.
	///     For combined throttle/brake input use 'VerticalInput' instead.
	/// </summary>
	[Range( 0, 1 ), Property, ReadOnly]
	public float Brakes
	{
		get => brakes;
		set => brakes = Math.Clamp( value, 0, 1 );
	}

	[Sync( SyncFlags.Interpolate ), Range( -1, 1 ), Property, ReadOnly]
	public float SteeringAngle
	{
		get => steerInput;
		set => steerInput = Math.Clamp( value, -1, 1 );
	}

	[Sync]
	public float Handbrake
	{
		get => handbrake;
		set => handbrake = Math.Clamp( value, 0, 1 );
	}

	public virtual void ResetInput()
	{
		VerticalInput = 0;
		Handbrake = 0;
	}

	/// <summary>
	/// Fired by the physics layer when haptic feedback is needed (e.g. collisions).
	/// The gameplay layer (Vehicle) subscribes and routes to the input device.
	/// </summary>
	public event Action<HapticEffect> HapticFeedbackRequested;

	protected void RequestHapticFeedback( HapticEffect effect )
	{
		HapticFeedbackRequested?.Invoke( effect );
	}
}
