namespace Sandbox.Driving;

public sealed class VehicleImpactMemory : Component
{
	public Vector3 Velocity { get; private set; }
	public Vector3 Origin { get; private set; }
	public TimeSince TimeSinceImpact { get; private set; } = 999f;

	public void Record( Vector3 velocity, Vector3 origin )
	{
		Velocity = velocity;
		Origin = origin;
		TimeSinceImpact = 0;
	}

	public bool TryGetRecent( float maxAge, out Vector3 velocity, out Vector3 origin )
	{
		velocity = Velocity;
		origin = Origin;
		return TimeSinceImpact <= maxAge && velocity.LengthSquared > 1f;
	}
}
