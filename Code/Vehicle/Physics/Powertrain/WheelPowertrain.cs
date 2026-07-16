using Sandbox;
using System;

namespace VeloX;

/// <summary>
/// Terminal link in the drivetrain chain: bridges the powertrain torque
/// pipeline to a physical <see cref="VeloXWheel"/>. Receives drive torque
/// from the parent differential, hands it off to the wheel's friction
/// solver, and returns the resulting counter-torque back up the chain.
/// </summary>
public partial class WheelPowertrain : PowertrainComponent
{
	protected override void OnAwake()
	{
		base.OnAwake();
		Name ??= Wheel.ToString();
	}
	[Property] public VeloXWheel Wheel { get; set; }

	protected override void OnStart()
	{
		_initialRollingResistance = Wheel.RollingResistanceTorque;
	}
	private float _initialRollingResistance;

	public override float QueryAngularVelocity( float angularVelocity, float dt )
	{
		InputAngularVelocity = OutputAngularVelocity = Wheel.AngularVelocity;

		return OutputAngularVelocity;
	}

	public override float QueryInertia()
	{
		// Calculate the base inertia of the wheel and scale it by the inverse of the dt.
		float dtScale = Math.Clamp( Time.Delta, 0.01f, 0.05f ) / 0.005f;
		float radius = Wheel.Radius;
		return 0.5f * Wheel.Mass * radius * radius * dtScale;
	}

	public void ApplyRollingResistanceMultiplier( float multiplier )
	{

		//Wheel.RollingResistanceTorque = _initialRollingResistance * multiplier;
	}
	public override float ForwardStep( float torque, float inertiaSum, float dt )
	{
		InputTorque = torque;
		InputInertia = inertiaSum;

		OutputTorque = InputTorque;
		OutputInertia = Wheel.BaseInertia + inertiaSum;

		//// Inline traction control: reduce drive torque only at low speed to prevent spinning in place
		//if ( Wheel.IsOnGround && OutputTorque > 0 )
		//{
		//	float wheelSpeed = Wheel.AngularVelocity * Wheel.Radius;
		//	float groundSpeed = Math.Abs( Wheel.LongitudinalSpeed );
		//	float slip = wheelSpeed - groundSpeed;
		//	if ( slip > 2f && groundSpeed < 3f )
		//	{
		//		float reduction = Math.Clamp( 1f - (slip - 2f) * 0.3f, 0.1f, 1f );
		//		OutputTorque *= reduction;
		//	}
		//}

		Wheel.DriveTorque = OutputTorque;
		Wheel.Inertia = OutputInertia;


		return Wheel.CounterTorque;
	}

	protected override void DrawGizmos()
	{

		if ( !Gizmo.IsSelected )
			return;
		Gizmo.Transform = Wheel.WorldTransform;
		Wheel?.GizmoDraw();

	}
}
