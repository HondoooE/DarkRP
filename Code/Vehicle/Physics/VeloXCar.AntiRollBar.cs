using Sandbox;
using System;

namespace VeloX;

/// <summary>
/// Anti-roll bar simulation: applies opposing vertical forces to left/right
/// wheels on each axle, proportional to their compression difference.
/// Reduces body roll in corners without increasing overall ride stiffness.
/// Front and rear stiffness are tuned independently.
/// </summary>
public partial class VeloXCar
{
	[Property, Feature( "Anti-Roll Bar" ), Range( 0, 50000 )]
	public float FrontAntiRollStiffness { get; set; } = 5000f;

	[Property, Feature( "Anti-Roll Bar" ), Range( 0, 50000 )]
	public float RearAntiRollStiffness { get; set; } = 3000f;

	private void UpdateAntiRollBar()
	{
		if ( Wheels.Count < 4 )
			return;

		VeloXWheel frontLeft = null, frontRight = null;
		VeloXWheel rearLeft = null, rearRight = null;

		foreach ( var w in Wheels )
		{
			bool isLeft = w.LocalPosition.y > 0;

			if ( w.IsFront )
			{
				if ( isLeft ) frontLeft = w;
				else frontRight = w;
			}
			else
			{
				if ( isLeft ) rearLeft = w;
				else rearRight = w;
			}
		}

		ApplyAxleAntiRoll( frontLeft, frontRight, FrontAntiRollStiffness );
		ApplyAxleAntiRoll( rearLeft, rearRight, RearAntiRollStiffness );
	}

	private void ApplyAxleAntiRoll( VeloXWheel left, VeloXWheel right, float stiffness )
	{
		if ( left is null || right is null || stiffness <= 0f )
			return;

		if ( !left.IsOnGround && !right.IsOnGround )
			return;

		float delta = left.Compression - right.Compression;
		float force = delta * stiffness;

		var up = WorldRotation.Up;

		if ( left.IsOnGround )
			Body.ApplyForceAt( left.ContactPosition, up * force.MeterToInch() );

		if ( right.IsOnGround )
			Body.ApplyForceAt( right.ContactPosition, up * -force.MeterToInch() );
	}
}
