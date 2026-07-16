using Sandbox.Rendering;

namespace Sandbox;

/// <summary>
/// Non-lethal electroshock weapon. Single shot with a 15-second recharge.
/// Hits knock the target out (ragdoll) via the existing BatonTakedown path.
/// Icon cooldown is displayed by <see cref="Sandbox.UI.TaserChargeHud"/>.
/// </summary>
public class TaserWeapon : BaseBulletWeapon
{
	[Property] public float Damage { get; set; } = 0f;
	[Property] public float RechargeSeconds { get; set; } = 15f;
	[Property] public float Range { get; set; } = 250f;
	[Property] public SoundEvent FireSound { get; set; }
	[Property] public SoundEvent HitSound { get; set; }

	// Taser has no magazine and no reload — override the BaseBulletWeapon hints
	// so the HUD doesn't advertise an R-to-reload binding that does nothing.
	public override IReadOnlyList<(string Action, string Label)> ControlHints => new[]
	{
		( "attack1", "Taze" ),
		( "attack2", "Aim" ),
	};

	/// <summary>
	/// When the last shot fired. 0 means fresh / ready to fire.
	/// Plain [Sync] on a client-owned weapon = owner-authoritative. The host-side
	/// cooldown (anti-spam guard) lives in <see cref="hostCooldowns"/> keyed by steam ID.
	/// </summary>
	[Sync] public TimeSince TimeSinceLastShot { get; set; } = 999f;

	/// <summary>
	/// Host-only: per-player fire cooldown. Authoritative against RPC spam regardless of
	/// what the client-owned [Sync] property reports.
	/// </summary>
	private static readonly Dictionary<long, RealTimeSince> hostCooldowns = new();

	/// <summary>
	/// Last taser to be equipped on the local client. Read by TaserChargeHud.
	/// </summary>
	public static TaserWeapon LocalActive { get; private set; }

	// ADS sight alignment is handled by the "aim_origin" GameObject inside taser_vm.prefab
	// — no manual AdsOffset needed. To fine-tune sight alignment, drag aim_origin in the editor.

	public override void OnEquipped( Player player )
	{
		base.OnEquipped( player );
		if ( player.IsValid() && player.IsLocalPlayer )
			LocalActive = this;
	}

	public override void OnHolstered( Player player )
	{
		base.OnHolstered( player );
		if ( LocalActive == this )
			LocalActive = null;
	}

	protected override void OnDestroy()
	{
		base.OnDestroy();
		if ( LocalActive == this )
			LocalActive = null;
	}

	/// <summary>
	/// 0..1 fraction of cooldown progress. 1 = ready.
	/// </summary>
	public float ChargeFraction => MathF.Min( 1f, (float)TimeSinceLastShot / MathF.Max( 0.01f, RechargeSeconds ) );
	public bool IsCharged => TimeSinceLastShot >= RechargeSeconds;
	public float SecondsRemaining => MathF.Max( 0f, RechargeSeconds - (float)TimeSinceLastShot );

	protected override float GetPrimaryFireRate() => RechargeSeconds;

	protected override bool WantsPrimaryAttack()
	{
		return Input.Pressed( "attack1" );
	}

	public override void PrimaryAttack()
	{
		if ( !IsCharged ) return;
		if ( !Owner.IsValid() ) return;

		var eye = Owner.EyeTransform;
		var tr = Scene.Trace.Ray( eye.Position, eye.Position + eye.Forward * Range )
			.IgnoreGameObjectHierarchy( Owner.GameObject )
			.WithoutTags( "playercontroller" )
			.UseHitboxes()
			.Run();

		var hitPlayer = tr.GameObject?.Root?.GetComponent<Player>();

		// Reset local charge immediately so the HUD pill snaps to "recharging" for responsiveness.
		// Host re-validates + applies authoritative reset via RequestFire.
		TimeSinceLastShot = 0f;

		BroadcastFireEffects( eye.Position, tr.Hit ? tr.EndPosition : eye.Position + eye.Forward * Range );

		RequestFire( hitPlayer?.SteamId ?? 0L, tr.EndPosition );
	}

	[Rpc.Host]
	private void RequestFire( long targetSteamId, Vector3 hitPos )
	{
		if ( !Networking.IsHost ) return;

		var caller = Player.FindForConnection( Rpc.Caller );
		if ( !caller.IsValid() ) return;

		// Host-side cooldown enforcement (authoritative against modded clients that
		// don't respect the owner-side TimeSinceLastShot sync)
		var callerSteamId = (long)Rpc.Caller.SteamId;
		if ( hostCooldowns.TryGetValue( callerSteamId, out var last ) && (float)last < RechargeSeconds )
			return;
		hostCooldowns[callerSteamId] = 0f;

		TimeSinceLastShot = 0f;

		if ( targetSteamId == 0L ) return;

		var target = Player.FindBySteamId( targetSteamId );
		if ( !target.IsValid() ) return;
		if ( target.Health <= 0 ) return;

		// Sanity: proximity check so a bad client can't tase across the map
		if ( caller.WorldPosition.Distance( target.WorldPosition ) > Range + 100f ) return;

		// Don't tase already-subdued or special-state targets
		if ( target.IsHandcuffed || target.IsIncapacitated || target.IsJailed || target.IsKidnapped )
			return;

		// Government targets (fellow LE, paramedic, mayor) CAN be tased to knock them
		// out — the handcuffs weapon blocks the cuff step on government targets, so
		// the arrest menu never opens. The auto-revive timer still wakes them up.

		// Apply stun via existing knockout pipeline (ragdoll + auto-wake in 10s)
		target.ApplyTaserStun();

		BroadcastHit( target.WorldPosition );
	}

	[Rpc.Broadcast]
	private void BroadcastFireEffects( Vector3 from, Vector3 to )
	{
		if ( Application.IsDedicatedServer ) return;

		// Play zap sound at origin (muzzle)
		if ( FireSound.IsValid() )
			GameObject.PlaySound( FireSound );

		// Offset the dart origin slightly in front of the eye so it doesn't spawn behind the camera
		var origin = from + (to - from).Normal * 30f;

		// Fire a visible dart that travels from muzzle to target + flash on impact
		TaserDartEffect.FireDart( origin, to );
	}

	[Rpc.Broadcast]
	private void BroadcastHit( Vector3 at )
	{
		if ( Application.IsDedicatedServer ) return;
		if ( HitSound.IsValid() )
			Sound.Play( HitSound, at );
	}
}

/// <summary>
/// Transient client-side visuals for the taser: a physical dart that travels from the
/// muzzle to the target, plus an impact flash. Client-only and not networked — each
/// client calls FireDart() from its local BroadcastFireEffects handler.
/// </summary>
public static class TaserDartEffect
{
	/// <summary>
	/// Speed the dart travels in units per second. Slow enough to be clearly visible
	/// over the taser's 250u range (~0.1s travel at point-blank, slightly longer at max range).
	/// </summary>
	private const float DartSpeed = 2500f;

	/// <summary>
	/// Impact flash duration after dart lands.
	/// </summary>
	private const float FlashDuration = 0.35f;

	/// <summary>
	/// Spawns a glowing dart that flies from <paramref name="from"/> to <paramref name="to"/>
	/// at <see cref="DartSpeed"/>, then triggers a flash at the impact point.
	/// </summary>
	public static void FireDart( Vector3 from, Vector3 to )
	{
		if ( Application.IsDedicatedServer ) return;
		if ( Game.ActiveScene == null ) return;

		// Safety: no-op if the travel vector is zero
		var delta = to - from;
		if ( delta.LengthSquared < 1f )
		{
			Flash( to, FlashDuration, Vector3.Down );
			return;
		}

		var go = new GameObject( true, "TaserDart" );
		go.WorldPosition = from;

		// Orient the dart along the travel direction
		var dir = delta.Normal;
		go.WorldRotation = Rotation.LookAt( dir );

		// Visual: thin elongated box (dart body) — stretched along forward (X in LookAt space)
		var visual = new GameObject( true, "DartVisual" );
		visual.SetParent( go );
		visual.LocalPosition = Vector3.Zero;
		visual.LocalRotation = Rotation.Identity;
		visual.LocalScale = new Vector3( 0.08f, 0.015f, 0.015f );

		var mr = visual.Components.Create<ModelRenderer>();
		mr.Model = Model.Load( "models/dev/box.vmdl" );
		mr.Tint = new Color( 0.5f, 0.85f, 1f );
		mr.RenderType = Sandbox.ModelRenderer.ShadowRenderType.Off;

		// Forward-facing spotlight so the glow only paints the surface the dart is heading
		// toward, instead of bleeding onto every nearby wall like an omnidirectional point light.
		var light = go.Components.Create<SpotLight>();
		light.LightColor = new Color( 0.5f, 0.85f, 1f );
		light.Radius = 80f;
		light.Attenuation = 0.8f;
		light.ConeInner = 12f;
		light.ConeOuter = 24f;

		_ = AnimateDart( go, from, to );
	}

	/// <summary>
	/// Impact glow at the dart's landing point. Uses a SpotLight aimed back along the dart's
	/// incoming direction so the flash paints only the impact surface — not every wall in
	/// the room like an omnidirectional point light would.
	/// </summary>
	public static void Flash( Vector3 position, float duration, Vector3 incomingDirection )
	{
		if ( Application.IsDedicatedServer ) return;
		if ( Game.ActiveScene == null ) return;

		var go = new GameObject( true, "TaserFlash" );
		go.WorldPosition = position - incomingDirection * 8f;
		go.WorldRotation = Rotation.LookAt( incomingDirection );

		var light = go.Components.Create<SpotLight>();
		light.LightColor = new Color( 0.5f, 0.85f, 1f );
		light.Radius = 120f;
		light.Attenuation = 1.2f;
		light.ConeInner = 20f;
		light.ConeOuter = 40f;

		_ = FadeAndDestroy( go, light, duration );
	}

	private static async System.Threading.Tasks.Task AnimateDart( GameObject dart, Vector3 from, Vector3 to )
	{
		var distance = from.Distance( to );
		var travelTime = MathF.Max( 0.05f, distance / DartSpeed );

		var elapsed = 0f;
		const float tick = 0.016f;

		while ( dart.IsValid() && elapsed < travelTime )
		{
			var t = elapsed / travelTime;
			dart.WorldPosition = Vector3.Lerp( from, to, t );
			await Sandbox.GameTask.DelaySeconds( tick );
			elapsed += tick;
		}

		if ( dart.IsValid() )
		{
			dart.WorldPosition = to;
			dart.Destroy();
		}

		// Bright flash at the impact point after the dart arrives — aimed back along
		// the dart's travel direction so it paints only the surface it hit.
		var incoming = (to - from).LengthSquared > 1f ? (to - from).Normal : Vector3.Down;
		Flash( to, FlashDuration, incoming );
	}

	private static async System.Threading.Tasks.Task FadeAndDestroy( GameObject go, SpotLight light, float duration )
	{
		var elapsed = 0f;
		while ( go.IsValid() && elapsed < duration )
		{
			var t = elapsed / duration;
			if ( light.IsValid() )
				light.Attenuation = 1.2f * ( 1f - t );
			await Sandbox.GameTask.DelaySeconds( 0.033f );
			elapsed += 0.033f;
		}

		if ( go.IsValid() )
			go.Destroy();
	}
}
