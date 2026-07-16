using System.Collections.Concurrent;
using VeloX;

namespace Sandbox;

public sealed class ExhaustComponent : Component
{
	[Property] public VeloXBase Controller { get; private set; }
	[Property] public Color Color { get; set; } = Color.Gray;
	[Property] public bool UseBackfire { get; private set; }
	[Property] public SoundEvent BackFireEvent { get; private set; } = ResourceLibrary.Get<SoundEvent>( "sounds/back_fire_pops/back_fire.sound" );

	private List<ParticleEffect> Effects;
	private ConcurrentDictionary<Particle, float> particleMap = [];
	private bool _wasRedlining = false;
	private TimeUntil _lastBackfireTime;
	private const float BACKFIRE_COOLDOWN = 0.2f; // Минимальная задержка между выстрелами

	protected override void OnStart()
	{
		Effects = Components.GetAll<ParticleEffect>( FindMode.EverythingInDescendants ).ToList();
		for ( int i = 0; i < Effects.Count; i++ )
		{
			var item = Effects[i];
			item.OnParticleCreated += OnParticleCreated;
			item.OnParticleDestroyed += OnParticleDestroyed;
			item.OnStep += OnStep;
		}
	}

	private void OnParticleDestroyed( Particle particle )
	{
		particleMap.TryRemove( particle, out _ );
	}

	private void OnParticleCreated( Particle particle )
	{
		particleMap.TryAdd( particle, Controller.Engine.RPMPercent + Controller.TotalSpeed / 1000 );
	}

	private void OnStep( Particle particle, float lifeDelta )
	{
		if ( particleMap.TryGetValue( particle, out float power ) )
		{
			power = 0.5f + power * 1.5f;
			particle.Alpha = MathX.Lerp( (1 - power), 0, lifeDelta );
		}
	}

	protected override void DrawGizmos()
	{
		if ( !Gizmo.IsSelected && !Gizmo.IsChildSelected )
			return;

		var effects = Components.GetAll<ParticleEffect>( FindMode.EverythingInDescendants ).ToList();

		foreach ( var effect in effects )
		{
			var localPos = Transform.World.PointToLocal( effect.WorldPosition );
			var localRot = Transform.World.RotationToLocal( effect.WorldRotation );

			using ( Gizmo.Scope( $"exhaust_{effect.Id}", new Transform( localPos, localRot ) ) )
			{
				Gizmo.Draw.Color = Color.WithAlpha( 0.9f );
				Gizmo.Draw.SolidSphere( Vector3.Zero, 2f );

				Gizmo.Draw.Color = Color.WithAlpha( 0.5f );
				for ( int i = 1; i <= 5; i++ )
				{
					float t = i / 5f;
					float radius = MathX.Lerp( 1.5f, 6f, t );
					float dist = i * 8f;
					Gizmo.Draw.LineCircle( Vector3.Forward * dist, Vector3.Forward, radius );
				}

				Gizmo.Draw.Color = Color.WithAlpha( 0.3f );
				Gizmo.Draw.Arrow( Vector3.Zero, Vector3.Forward * 45f, 6f, 1.5f );
			}
		}
	}

	protected override void OnFixedUpdate()
	{
		if ( Controller is null || Controller.Engine is null || Controller.Body is null )
			return;

		var engine = Controller.Engine;
		var rpm = engine.RPMPercent;
		var power = 0.5f + (rpm < 0.5f ? rpm * 2 : rpm) * 1.5f;
		bool shouldBackfire = false;

		if ( UseBackfire || Controller.Engine.RPMMult > 1 )
		{
			var isRedlining = Controller.Engine.RPMMult > 1.2f ? rpm > 0.9f : rpm > 0.8f;
			var isHighThrottle = Controller.Throttle > 0.8f;
			var isShifting = Controller.Transmission.IsShifting;
			var isDecelerating = Controller.Throttle < 0.1f && rpm > 0.7f;


			// 1. Сброс газа на высоких оборотах (самый частый случай выстрелов)
			if ( isDecelerating && rpm > 0.7f && _lastBackfireTime )
			{
				shouldBackfire = Game.Random.Float( 0, 1 ) > 0.7f; // 30% шанс на выстрел при сбросе
			}

			// 2. Переключение передач на высоких оборотах
			if ( isShifting && rpm > 0.8f && _lastBackfireTime )
			{
				shouldBackfire = Game.Random.Float( 0, 1 ) > 0.5f; // 50% шанс при переключении
			}

			// 3. Выход из красной зоны (срабатывание ограничителя)
			if ( _wasRedlining && !isRedlining && _lastBackfireTime )
			{
				shouldBackfire = true;
			}

			if ( isRedlining && isHighThrottle && !_wasRedlining && _lastBackfireTime )
			{
				shouldBackfire = Game.Random.Float( 0, 1 ) > 0.8f;
			}

			if ( shouldBackfire )
			{
				shouldBackfire = Controller.EngineIgnition && Controller.Transmission.Gear < 5;
			}

			if ( shouldBackfire )
			{
				var handle = Sound.Play( BackFireEvent );
				handle.Position = WorldPosition;
				handle.Volume = Game.Random.Float( 0.8f, 1.2f );
				handle.Pitch = Game.Random.Float( 0.9f, 1.1f );
				_lastBackfireTime = Game.Random.Float( BACKFIRE_COOLDOWN * 0.1f, BACKFIRE_COOLDOWN * 1.5f );
			}

			_wasRedlining = isRedlining;
		}

		for ( int i = 0; i < Effects.Count; i++ )
		{
			var item = Effects[i];
			if ( shouldBackfire )
			{

				var prefab = GameObject.GetPrefab( "prefabs/backfire.prefab" );
				prefab?.Clone( new CloneConfig()
				{
					Name = "backfire",
					Parent = item.GameObject,
					Transform = global::Transform.Zero.Add( Vector3.Forward * 5, false ),
					StartEnabled = true,
				} );
			}
			item.Enabled = Controller.EngineIgnition;
			ParticleVector3 vel = Controller.Body.GetVelocityAtPoint( item.WorldPosition ) +
								 item.WorldRotation.Forward * power * Game.Random.Int( 10, 70 );
			item.InitialVelocity = vel;
			item.Tint = Color;
		}
	}
}
