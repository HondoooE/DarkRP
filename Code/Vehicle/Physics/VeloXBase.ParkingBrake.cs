namespace VeloX;

public abstract partial class VeloXBase
{
	public bool LockAllWheelsWithParkingBrake { get; private set; }

	public void ApplyParkingBrake( bool stopWheelSpin = false, bool lockAllWheels = false )
	{
		LockAllWheelsWithParkingBrake = lockAllWheels;
		Throttle = 0f;
		Brakes = 1f;
		Handbrake = 1f;
		FullSteer = false;

		if ( !stopWheelSpin || Wheels is null )
			return;

		foreach ( var wheel in Wheels )
		{
			if ( wheel.IsValid() )
				wheel.StopSpin();
		}
	}

	public void ReleaseParkingBrakeLock()
	{
		LockAllWheelsWithParkingBrake = false;
	}
}
