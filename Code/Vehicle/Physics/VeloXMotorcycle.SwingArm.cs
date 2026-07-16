namespace VeloX;

/// <summary>
/// Swing arm visual for the motorcycle.
/// Rotates a swing arm model in pitch so it always points from its
/// pivot toward the rear wheel axle, following suspension travel.
/// </summary>
public partial class VeloXMotorcycle
{
	[Property, Feature( "Swing Arm" )] public GameObject SwingArm { get; set; }

	private VeloXWheel _rearWheel;
	private Rotation _swingArmInitRotation;
	private float _swingArmRestPitch;

	private void InitSwingArm()
	{
		if ( !SwingArm.IsValid() )
			return;

		for ( int i = 0; i < Wheels.Count; i++ )
		{
			if ( !Wheels[i].IsFront )
			{
				_rearWheel = Wheels[i];
				break;
			}
		}

		if ( _rearWheel is null )
			return;

		_swingArmInitRotation = SwingArm.LocalRotation;

		// Store the rest-state pitch so we only apply the delta from suspension travel
		var dir = _rearWheel.LocalPosition - SwingArm.LocalPosition;
		_swingArmRestPitch = MathF.Atan2( MathF.Abs( dir.x ), dir.z );
	}

	private void UpdateSwingArm()
	{
		if ( !SwingArm.IsValid() || _rearWheel is null )
			return;

		var dir = _rearWheel.LocalPosition - SwingArm.LocalPosition;
		float currentPitch = MathF.Atan2( MathF.Abs( dir.x ), dir.z );
		float deltaPitch = (currentPitch - _swingArmRestPitch).RadianToDegree();

		SwingArm.LocalRotation = _swingArmInitRotation * Rotation.FromPitch( -deltaPitch );
	}
}
