public sealed class TaserWeapon : BaseCarryable
{
	[Property] public float Range { get; set; } = 350f;
	[Property] public float RechargeSeconds { get; set; } = 15f;
	[Property] public float StunSeconds { get; set; } = 6f;
	[Property] public SoundEvent FireSound { get; set; }
	[Property] public SoundEvent HitSound { get; set; }

	TimeSince timeSinceShot = 999f;

	public TaserWeapon()
	{
		DisplayName = "Taser";
		HoldType = Sandbox.Citizen.CitizenAnimationHelper.HoldTypes.Pistol;
	}

	public override void OnControl( Player player )
	{
		base.OnControl( player );

		if ( !Input.Pressed( "attack1" ) )
			return;

		if ( timeSinceShot < RechargeSeconds )
			return;

		timeSinceShot = 0;

		var tr = Scene.Trace.Ray( AimRay, Range )
			.IgnoreGameObjectHierarchy( AimIgnoreRoot )
			.WithoutTags( "playercontroller" )
			.Radius( 4f )
			.UseHitboxes()
			.Run();

		var hitPosition = tr.Hit ? tr.HitPosition : AimRay.Position + AimRay.Forward * Range;
		var target = tr.GameObject?.GetComponentInParent<Player>();

		PlayTaserEffects( hitPosition, target.IsValid() );
		RequestTase( target?.PlayerId ?? Guid.Empty, hitPosition );
		Input.Clear( "attack1" );
	}

	[Rpc.Host]
	void RequestTase( Guid targetPlayerId, Vector3 hitPosition )
	{
		var shooter = Player.FindForConnection( Rpc.Caller );
		if ( !shooter.IsValid() || shooter.Health <= 0 )
			return;

		if ( targetPlayerId == Guid.Empty )
			return;

		var target = Player.For( targetPlayerId );
		if ( !target.IsValid() || target == shooter || target.Health <= 0 )
			return;

		if ( shooter.WorldPosition.Distance( target.WorldPosition ) > Range + 96f )
			return;

		target.ApplyTaserStun( StunSeconds, shooter );
	}

	[Rpc.Broadcast]
	void PlayTaserEffects( Vector3 hitPosition, bool hitPlayer )
	{
		if ( Application.IsDedicatedServer )
			return;

		GameObject.PlaySound( FireSound );

		if ( hitPlayer )
			Sound.Play( HitSound, hitPosition );
	}
}
