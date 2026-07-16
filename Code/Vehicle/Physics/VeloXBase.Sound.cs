using Sandbox.Audio;

namespace VeloX;


public abstract partial class VeloXBase : Component.ICollisionListener
{
	private static Mixer ImpactMixer = Mixer.FindMixerByName( "Impact" );
	private const float CollisionSoundCooldown = 0.35f;
	private const float DefaultCollisionSoundMinSpeed = 100f;
	private const float CharacterCollisionSoundMinSpeed = 260f;
	private TimeSince _timeSinceCollisionSound = 999f;

	[Property, Feature( "Effects" ), Group( "Sound" )]
	public SoundEvent SuspensionHeavySound { get; protected set; } = ResourceLibrary.Get<SoundEvent>( "sounds/suspension/compress_heavy.sound" );

	[Property, Feature( "Effects" ), Group( "Sound" )]
	public SoundEvent SuspensionDownSound { get; protected set; } = ResourceLibrary.Get<SoundEvent>( "sounds/suspension/pneumatic_down.sound" );

	[Property, Feature( "Effects" ), Group( "Sound" )]
	public SoundEvent SuspensionUpSound { get; protected set; } = ResourceLibrary.Get<SoundEvent>( "sounds/suspension/pneumatic_up.sound" );

	[Property, Feature( "Effects" ), Group( "Sound" )]
	public SoundEvent SoftCollisionSound { get; protected set; } = ResourceLibrary.Get<SoundEvent>( "sounds/collisions/car_light.sound" );

	[Property, Feature( "Effects" ), Group( "Sound" )]
	public SoundEvent HardCollisionSound { get; protected set; } = ResourceLibrary.Get<SoundEvent>( "sounds/collisions/car_heavy.sound" );

	[Property, Feature( "Effects" ), Group( "Sound" )]
	public SoundEvent VehicleScrapeSound { get; protected set; } = ResourceLibrary.Get<SoundEvent>( "sounds/collisions/metal_scrape.sound" );

	[Property, Feature( "Effects" ), Group( "Particle" )]
	public GameObject MetalImpactEffect { get; protected set; } = GameObject.GetPrefab( "effects/metal_impact.prefab" );
	void ICollisionListener.OnCollisionStart( Collision collision )
	{

		var speed = MathF.Abs( collision.Contact.NormalSpeed );
		var surfaceNormal = collision.Contact.Normal;
		var minSpeed = IsCharacterCollision( collision.Other.GameObject )
			? CharacterCollisionSoundMinSpeed
			: DefaultCollisionSoundMinSpeed;

		if ( speed < minSpeed || _timeSinceCollisionSound < CollisionSoundCooldown )
			return;

		_timeSinceCollisionSound = 0;

		var isHardHit = speed > 300;
		var volume = Math.Clamp( speed / 400f, 0, 1 );
		var sound = Sound.Play( SoftCollisionSound, WorldPosition );
		ImpactMixer ??= Mixer.FindMixerByName( "Impact" );
		sound.TargetMixer = ImpactMixer;
		sound.Volume = volume;

		if ( MetalImpactEffect.IsValid() )
		{
			var effectRotation = Rotation.LookAt( surfaceNormal.Normal, Vector3.Up );
			var effect = MetalImpactEffect.Clone( new CloneConfig
			{
				StartEnabled = true,
				Transform = new Transform( collision.Contact.Point, effectRotation )
			} );

			var emitter = effect.Components.Get<ParticleConeEmitter>( FindMode.EverythingInSelfAndDescendants );
			if ( emitter.IsValid() )
				emitter.Burst = speed / 2;
		}

		if ( isHardHit )
		{
			var hardSound = Sound.Play( HardCollisionSound, WorldPosition );
			hardSound.TargetMixer = ImpactMixer;
			hardSound.Volume = volume;
			RequestHapticFeedback( HapticEffect.HardImpact );
		}
		else if ( surfaceNormal.Dot( -collision.Contact.Speed.Normal ) < 0.5f )
		{
			var scrapSound = Sound.Play( VehicleScrapeSound, WorldPosition );
			scrapSound.TargetMixer = ImpactMixer;
			scrapSound.Volume = 0.4f;
			RequestHapticFeedback( HapticEffect.SoftImpact );
		}
	}

	private static bool IsCharacterCollision( GameObject other )
	{
		if ( !other.IsValid() )
			return false;

		if ( other.Tags.Has( "player" ) || other.Tags.Has( "playercontroller" ) || other.Tags.Has( "npc" ) )
			return true;

		return other.Components.Get<PlayerController>( FindMode.EverythingInSelfAndAncestors ).IsValid()
			|| other.Components.Get<Sandbox.Npcs.Npc>( FindMode.EverythingInSelfAndAncestors ).IsValid();
	}
}
