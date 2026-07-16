using Sandbox;
using System;

namespace VeloX;


public partial class VeloXWheel
{

	private GameObject SmokeObject;
	public const float MIN_DRIFT_ANGLE = 10f;
	public const float MIN_DRIFT_SPEED = 30f;
	public const float MAX_DRIFT_ANGLE = 110f;
	[Property] public Color SmokeColor { get; set; } = Color.White;
	public bool TireTest { get; set; } = false;

	private float _smokeIntensity;
	private float _smoothSlip;
	private ParticleSphereEmitter _cachedEmitter;
	private ParticleEffect _cachedEffect;
	private Color _lastSmokeColor;

	protected override void OnStart()
	{
		if ( Scene.IsEditor )
			return;
		base.OnStart();

		SmokeObject = GameObject.GetPrefab( "prefabs/particles/tire_smoke.prefab" )?.Clone( new CloneConfig() { Parent = GameObject, StartEnabled = true } );
		if ( !SmokeObject.IsValid() )
			return;
		SmokeObject.Flags = SmokeObject.Flags.WithFlag( GameObjectFlags.NotNetworked, true );

		_cachedEmitter = SmokeObject.Components.Get<ParticleSphereEmitter>( FindMode.EverythingInSelfAndDescendants );
		_cachedEmitter.Enabled = false;
		_cachedEffect = SmokeObject.Components.Get<ParticleEffect>( FindMode.EverythingInSelfAndDescendants );
		_cachedEffect.OnStep = OnSmokeStep;
		_cachedEffect.OnParticleCreated = OnSmokeParticleCreated;

		_cachedEffect.MaxParticles = 500;
		_cachedEffect.Damping = 0.25f;
		_cachedEffect.ApplyRotation = true;
		_cachedEffect.ApplyShape = true;
		_cachedEffect.Roll = new()
		{
			Type = ParticleFloat.ValueType.Range,
			Evaluation = ParticleFloat.EvaluationType.Seed,
			ConstantA = 0,
			ConstantB = 360,
		};
		_cachedEffect.Scale = new()
		{
			Type = ParticleFloat.ValueType.Range,
			Evaluation = ParticleFloat.EvaluationType.Life,
			ConstantA = 30,
			ConstantB = 120,
		};
		_cachedEffect.Force = true;
		_cachedEffect.ForceDirection = Vector3.Up * 4f;
		_cachedEffect.SheetSequence = true;
		_cachedEffect.SequenceSpeed = 0.3f;
		_cachedEffect.SequenceTime = 1.5f;
		_cachedEffect.ApplyColor = true;
		_cachedEffect.Gradient = new()
		{
			Type = ParticleGradient.ValueType.Range,
			Evaluation = ParticleGradient.EvaluationType.Particle,
			ConstantA = SmokeColor.WithAlpha( 0.85f ),
			ConstantB = Color.Transparent,
		};
		_cachedEffect.StartVelocity = new()
		{
			Type = ParticleFloat.ValueType.Range,
			Evaluation = ParticleFloat.EvaluationType.Seed,
			ConstantA = 3,
			ConstantB = 12,
		};
		_lastSmokeColor = SmokeColor;
	}

	private void OnSmokeStep( Particle particle, float lifeDelta )
	{
		// Hold opacity for ~60% of life, then smooth fade out
		float alpha;
		if ( lifeDelta < 0.6f )
			alpha = 1f;
		else
			alpha = 1f - MathF.Pow( (lifeDelta - 0.6f) / 0.4f, 1.2f );
		particle.Alpha = alpha;

		// Very gentle rise — smoke hugs the ground early, then slowly lifts
		particle.Velocity += Vector3.Up * (2f + 10f * lifeDelta * lifeDelta) * Time.Delta;
	}

	private void OnSmokeParticleCreated( Particle particle )
	{
		float intensity = Math.Clamp( _smokeIntensity, 0, 1 );
		float size = 5f + intensity * 12f;
		particle.Size = new Vector3( size, size, size );
	}

	public float GetSlip()
	{
		if ( !IsOnGround )
			return 0;
		var val = Math.Abs( LateralSlip ) + Math.Abs( LongitudinalSlip );
		_smoothSlip = _smoothSlip.LerpTo( val, 0.06f );
		return _smoothSlip;
	}

	private void UpdateSmoke()
	{
		if ( SmokeObject is null || _cachedEmitter is null || _cachedEffect is null )
			return;

		if ( !GraphicsSettings.EnableTireSmoke )
		{
			_cachedEmitter.Enabled = false;
			_smokeIntensity = 0;
			return;
		}

		SmokeObject.WorldPosition = ContactPosition + Vehicle.WorldRotation.Down * Radius.MeterToInch();

		float slip = GetSlip();
		float rawIntensity = Math.Max( 0, (slip - 0.65f) / 1.15f );
		rawIntensity = Math.Clamp( rawIntensity, 0, 1 );

		float dt = Time.Delta;
		float smoothRate = rawIntensity > _smokeIntensity ? 4f : 2f;
		_smokeIntensity = _smokeIntensity.LerpTo( rawIntensity, smoothRate * dt );

		bool active = _smokeIntensity > 0.01f;

		_cachedEmitter.Enabled = active || TireTest;
		_cachedEmitter.Radius = Width.MeterToInch() * 0.5f;
		_cachedEmitter.Velocity = 0;
		_cachedEmitter.Duration = 5f;
		_cachedEmitter.Burst = 1;

		if ( TireTest )
		{
			_cachedEmitter.Rate = 20f;
		}
		else
		{
			_cachedEmitter.Rate = 10f + _smokeIntensity * 55f;
		}
		_cachedEmitter.RateOverDistance = 0f;

		_cachedEffect.StartDelay = 0;

		// Inherit vehicle velocity so smoke trails behind the car + slide direction spread
		Vector3 vehicleVel = Vehicle.Body.GetVelocityAtPoint( SmokeObject.WorldPosition );
		Vector3 slideDir = hitForwardDirection * LongitudinalSlip + hitSidewaysDirection * LateralSlip;
		_cachedEffect.InitialVelocity = vehicleVel * 0.4f + slideDir * 5f;

		if ( _lastSmokeColor != SmokeColor )
		{
			_lastSmokeColor = SmokeColor;
			_cachedEffect.Gradient = new()
			{
				Type = ParticleGradient.ValueType.Range,
				Evaluation = ParticleGradient.EvaluationType.Particle,
				ConstantA = SmokeColor.WithAlpha( 0.85f ),
				ConstantB = Color.Transparent,
			};
		}
	}
}
