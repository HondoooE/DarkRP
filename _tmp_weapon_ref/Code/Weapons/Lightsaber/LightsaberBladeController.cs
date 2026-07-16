using System.Collections.Generic;
using System.Linq;

/// <summary>
/// GameObjectSystem that owns all client-side visual/audio effects for lightsabers.
/// Per constraint #60, visual state broadcasts for client-owned weapons must go through a
/// GameObjectSystem with static [Rpc.Broadcast] methods, not through the weapon component itself.
/// </summary>
public sealed class LightsaberBladeController : GameObjectSystem<LightsaberBladeController>
{
	// Tracks the dynamic glow-light attached near each player's lightsaber, created locally on each client.
	// The actual blade visual is driven by LS_open / LS_close sequences on the weapon's SkinnedModelRenderer.
	private static readonly Dictionary<long, GameObject> activeBladeLights = new();

	// Tracks active lightning channels for client-side rendering. Keyed by caster steamId — no locked victim.
	private static readonly Dictionary<long, RealTimeSince> lightningStartedAt = new();

	public LightsaberBladeController( Scene scene ) : base( scene )
	{
		Listen( Stage.StartUpdate, 0, TickVisuals, "LightsaberBladeTick" );
	}

	// --- Per-frame visual tick ---

	void TickVisuals()
	{
		if ( Application.IsDedicatedServer ) return;

		// Keep glow lights anchored to each player's hand bone (bone can be recreated on respawn)
		foreach ( var pair in activeBladeLights.ToList() )
		{
			var steamId = pair.Key;
			var lightGo = pair.Value;
			if ( !lightGo.IsValid() )
			{
				activeBladeLights.Remove( steamId );
				continue;
			}

			var player = Player.FindBySteamId( steamId );
			if ( !player.IsValid() )
			{
				lightGo.Destroy();
				activeBladeLights.Remove( steamId );
				continue;
			}

			var handBone = GetHandBone( player );
			if ( handBone.IsValid() && lightGo.Parent != handBone )
			{
				lightGo.SetParent( handBone, false );
				lightGo.LocalPosition = new Vector3( 0, 0, 40f );
				lightGo.LocalRotation = Rotation.Identity;
			}
		}

		// Prune expired lightning channels
		foreach ( var (casterId, startedAt) in lightningStartedAt.ToList() )
		{
			if ( startedAt > LightsaberWeapon.LightningDuration + 0.2f )
				lightningStartedAt.Remove( casterId );
		}

		// Draw active lightning beams — trace forward from the caster's eye and render to
		// wherever the aim ray first connects (world geometry or a player). No target lock.
		foreach ( var casterId in lightningStartedAt.Keys.ToList() )
		{
			var caster = Player.FindBySteamId( casterId );
			if ( !caster.IsValid() ) continue;

			var eyes = caster.EyeTransform;
			var origin = eyes.Position;
			var aimEnd = origin + eyes.Rotation.Forward * LightsaberWeapon.LightningRange;
			var tr = Game.ActiveScene.Trace.Ray( origin, aimEnd )
				.IgnoreGameObjectHierarchy( caster.GameObject )
				.WithoutTags( "playercontroller" )
				.Run();
			var endpoint = tr.Hit ? tr.EndPosition : aimEnd;

			DrawLightningBeam( origin, endpoint );
		}

		TickScaleTweens();
	}

	// --- Hand bone helper ---

	private static GameObject GetHandBone( Player player )
	{
		if ( !player.IsValid() ) return null;
		if ( !player.Controller.IsValid() ) return null;
		if ( !player.Controller.Renderer.IsValid() ) return null;

		return player.Controller.Renderer.GetBoneObject( "hold_r" )
			?? player.Controller.Renderer.GetBoneObject( "hold_R" )
			?? player.Controller.Renderer.GetBoneObject( "hand_R" );
	}

	// --- Apply weapon blade state after broadcast ---

	private static void SetWeaponBladeOn( long steamId, bool on )
	{
		var player = Player.FindBySteamId( steamId );
		if ( !player.IsValid() ) return;

		var weapon = player.Components.GetAll<LightsaberWeapon>( FindMode.EverythingInSelfAndDescendants ).FirstOrDefault();
		if ( weapon.IsValid() )
			weapon.ApplyBladeState( on );
	}

	// --- Blade ignite / extinguish ---

	[Rpc.Broadcast]
	public static void BroadcastBladeState( long steamId, bool on )
	{
		SetWeaponBladeOn( steamId, on );

		if ( Application.IsDedicatedServer ) return;

		if ( on )
			CreateBladeVisual( steamId );
		else
			DestroyBladeVisual( steamId );

		PlayBladeSound( steamId, on );
	}

	// Creates a dynamic glow-light near the blade for lighting the scene.
	// The actual blade geometry is the cloud model's LS_open animation driven via LightsaberWeapon.ApplyBladeState.
	private static void CreateBladeVisual( long steamId )
	{
		var player = Player.FindBySteamId( steamId );
		if ( !player.IsValid() ) return;

		if ( activeBladeLights.TryGetValue( steamId, out var existing ) && existing.IsValid() )
			existing.Destroy();

		var handBone = GetHandBone( player );
		if ( !handBone.IsValid() ) return;

		var jobId = player.PlayerData?.JobId ?? "";
		var color = jobId == "sith" ? LightsaberWeapon.SithBladeColor : LightsaberWeapon.JediBladeColor;

		var lightGo = new GameObject( "LightsaberGlow" );
		lightGo.SetParent( handBone, false );
		lightGo.LocalPosition = new Vector3( 0, 0, 40f );
		lightGo.LocalRotation = Rotation.Identity;

		var light = lightGo.AddComponent<PointLight>();
		light.LightColor = color * 2f;
		light.Radius = 250f;
		light.Attenuation = 2f;
		light.Shadows = false;

		activeBladeLights[steamId] = lightGo;
	}

	private static void DestroyBladeVisual( long steamId )
	{
		if ( activeBladeLights.TryGetValue( steamId, out var go ) && go.IsValid() )
			go.Destroy();
		activeBladeLights.Remove( steamId );
	}

	private static void PlayBladeSound( long steamId, bool on )
	{
		if ( Application.IsDedicatedServer ) return;
		var player = Player.FindBySteamId( steamId );
		if ( !player.IsValid() ) return;

		var path = on ? "sounds/lightsaber/ignite.sound" : "sounds/lightsaber/extinguish.sound";
		Sound.Play( path, player.WorldPosition );
	}

	// --- Strike effect ---

	[Rpc.Host]
	public static void RequestStrikeEffect( long steamId, Vector3 hitPos, bool hit )
	{
		BroadcastStrikeEffect( steamId, hitPos, hit );
	}

	[Rpc.Broadcast]
	private static void BroadcastStrikeEffect( long steamId, Vector3 hitPos, bool hit )
	{
		if ( Application.IsDedicatedServer ) return;

		var player = Player.FindBySteamId( steamId );
		if ( player.IsValid() && player.Controller.IsValid() && player.Controller.Renderer.IsValid() )
		{
			player.Controller.Renderer.Set( "holdtype_attack", 1 );
			player.Controller.Renderer.Set( "b_attack", true );
		}

		// First-person swing — only meaningful for the weapon owner (ViewModel is null on other clients)
		if ( player.IsValid() )
		{
			var weapon = player.Components.GetAll<LightsaberWeapon>( FindMode.EverythingInSelfAndDescendants ).FirstOrDefault();
			weapon?.ViewModel?.Components.Get<ViewModel>( FindMode.EverythingInSelfAndChildren )?.OnAttack();
		}

		if ( player.IsValid() )
			Sound.Play( "sounds/lightsaber/swing.sound", player.WorldPosition );

		if ( hit )
			Sound.Play( "sounds/lightsaber/hit.sound", hitPos );
	}

	// --- Push effect ---

	[Rpc.Broadcast]
	public static void BroadcastPushEffect( long casterSteamId, Vector3 origin )
	{
		if ( Application.IsDedicatedServer ) return;

		var player = Player.FindBySteamId( casterSteamId );
		if ( player.IsValid() )
			Sound.Play( "sounds/lightsaber/force_push.sound", player.WorldPosition );

		// Expanding shockwave: brief sphere scale-out
		var burstGo = new GameObject( "ForcePushBurst" );
		burstGo.WorldPosition = origin;

		var jobId = player?.PlayerData?.JobId ?? "";
		var color = jobId == "sith" ? LightsaberWeapon.SithBladeColor : LightsaberWeapon.JediBladeColor;

		var mr = burstGo.AddComponent<ModelRenderer>();
		mr.Model = Model.Load( "models/dev/sphere.vmdl" );
		mr.MaterialOverride = Material.Load( "materials/dev/primary_white_emissive.vmat" );
		mr.Tint = color.WithAlpha( 0.3f );

		burstGo.WorldScale = Vector3.One * 0.3f;
		AnimateAndDestroy( burstGo, durationSeconds: 0.35f, startScale: 0.3f, endScale: 3.5f );
	}

	// --- Pull tendril ---

	[Rpc.Broadcast]
	public static void BroadcastPullTendril( long casterSteamId, Vector3 from, Vector3 to )
	{
		if ( Application.IsDedicatedServer ) return;

		var player = Player.FindBySteamId( casterSteamId );
		if ( player.IsValid() )
			Sound.Play( "sounds/lightsaber/force_pull.sound", player.WorldPosition );

		DrawTransientLine( from, to, 0.4f, 3f );
	}

	private static void DrawTransientLine( Vector3 a, Vector3 b, float durationSeconds, float thickness )
	{
		var delta = b - a;
		var dist = delta.Length;
		if ( dist < 1f ) return;

		var go = new GameObject( true, "ForceTendril" );
		go.WorldPosition = (a + b) * 0.5f;
		go.WorldRotation = Rotation.LookAt( delta.Normal );
		go.WorldScale = new Vector3( dist / 32f, thickness / 32f, thickness / 32f );

		var mr = go.Components.Create<ModelRenderer>();
		mr.Model = Model.Load( "models/dev/box.vmdl" );
		mr.MaterialOverride = Material.Load( "materials/dev/primary_white_emissive.vmat" );
		mr.Tint = new Color( 0.3f, 0.8f, 1f, 0.9f );
		mr.RenderType = Sandbox.ModelRenderer.ShadowRenderType.Off;

		_ = DestroyAfterAsync( go, durationSeconds );
	}

	private static async Task DestroyAfterAsync( GameObject go, float seconds )
	{
		await GameTask.DelaySeconds( seconds );
		if ( go.IsValid() )
			go.Destroy();
	}

	// --- Jump burst ---

	[Rpc.Broadcast]
	public static void BroadcastJumpBurst( long casterSteamId, Vector3 pos )
	{
		if ( Application.IsDedicatedServer ) return;

		var player = Player.FindBySteamId( casterSteamId );
		if ( player.IsValid() )
			Sound.Play( "sounds/lightsaber/force_jump.sound", player.WorldPosition );

		var go = new GameObject( "ForceJumpBurst" );
		go.WorldPosition = pos + Vector3.Up * 2f;

		var jobId = player?.PlayerData?.JobId ?? "";
		var color = jobId == "sith" ? LightsaberWeapon.SithBladeColor : LightsaberWeapon.JediBladeColor;

		var mr = go.AddComponent<ModelRenderer>();
		mr.Model = Model.Load( "models/dev/sphere.vmdl" );
		mr.MaterialOverride = Material.Load( "materials/dev/primary_white_emissive.vmat" );
		mr.Tint = color.WithAlpha( 0.4f );

		go.WorldScale = Vector3.One * 0.5f;
		AnimateAndDestroy( go, durationSeconds: 0.3f, startScale: 0.5f, endScale: 2.0f );
	}

	// --- Saber Lock ---

	[Rpc.Broadcast]
	public static void BroadcastSaberLock( Vector3 pos )
	{
		if ( Application.IsDedicatedServer ) return;
		Sound.Play( "sounds/lightsaber/saber_lock.sound", pos );

		var go = new GameObject( "SaberLockClash" );
		go.WorldPosition = pos;

		var mr = go.AddComponent<ModelRenderer>();
		mr.Model = Model.Load( "models/dev/sphere.vmdl" );
		mr.MaterialOverride = Material.Load( "materials/dev/primary_white_emissive.vmat" );
		mr.Tint = new Color( 1f, 1f, 0.6f, 0.6f );

		go.WorldScale = Vector3.One * 0.3f;
		AnimateAndDestroy( go, durationSeconds: 0.5f, startScale: 0.3f, endScale: 2.0f );
	}

	// --- Heal Glow ---

	[Rpc.Broadcast]
	public static void BroadcastHealGlow( long casterSteamId, Vector3 pos )
	{
		if ( Application.IsDedicatedServer ) return;

		var player = Player.FindBySteamId( casterSteamId );
		if ( player.IsValid() )
			Sound.Play( "sounds/lightsaber/heal.sound", player.WorldPosition );

		var go = new GameObject( "ForceHealGlow" );
		go.WorldPosition = pos + Vector3.Up * 36f;

		var mr = go.AddComponent<ModelRenderer>();
		mr.Model = Model.Load( "models/dev/sphere.vmdl" );
		mr.MaterialOverride = Material.Load( "materials/dev/primary_white_emissive.vmat" );
		mr.Tint = new Color( 0.5f, 1f, 0.7f, 0.35f );

		go.WorldScale = Vector3.One * 0.5f;
		AnimateAndDestroy( go, durationSeconds: 1.2f, startScale: 0.5f, endScale: 1.8f );
	}

	// --- Lightning ---

	[Rpc.Broadcast]
	public static void BroadcastLightningStart( long casterSteamId )
	{
		if ( Application.IsDedicatedServer ) return;

		lightningStartedAt[casterSteamId] = 0f;

		var caster = Player.FindBySteamId( casterSteamId );
		if ( caster.IsValid() )
			Sound.Play( "sounds/lightsaber/lightning.sound", caster.WorldPosition );
	}

	private static void DrawLightningBeam( Vector3 from, Vector3 to )
	{
		// Zig-zag between from and to rendered as short-lived box segments
		var segments = 6;
		var delta = (to - from) / segments;
		var prev = from;
		var perp = Vector3.Cross( delta.Normal, Vector3.Up ).Normal;

		for ( int i = 1; i <= segments; i++ )
		{
			var midpoint = from + delta * i;
			if ( i < segments )
			{
				var jitter = Random.Shared.Float( -12f, 12f );
				midpoint += perp * jitter + Vector3.Up * Random.Shared.Float( -4f, 4f );
			}

			SpawnLightningSegment( prev, midpoint );
			prev = midpoint;
		}
	}

	private static void SpawnLightningSegment( Vector3 a, Vector3 b )
	{
		var delta = b - a;
		var dist = delta.Length;
		if ( dist < 1f ) return;

		var go = new GameObject( true, "LightningBolt" );
		go.WorldPosition = (a + b) * 0.5f;
		go.WorldRotation = Rotation.LookAt( delta.Normal );
		go.WorldScale = new Vector3( dist / 32f, 0.05f, 0.05f );

		var mr = go.Components.Create<ModelRenderer>();
		mr.Model = Model.Load( "models/dev/box.vmdl" );
		mr.MaterialOverride = Material.Load( "materials/dev/primary_white_emissive.vmat" );
		mr.Tint = new Color( 0.85f, 0.35f, 1f, 1f );
		mr.RenderType = Sandbox.ModelRenderer.ShadowRenderType.Off;

		_ = DestroyAfterAsync( go, 0.08f );
	}

	// --- Denied sound (local, for UI feedback only) ---

	public static void PlayLocalDenied()
	{
		if ( Application.IsDedicatedServer ) return;
		Sound.Play( "sounds/lightsaber/denied.sound" );
	}

	// --- Utility: tween + destroy using tick list ---

	private record struct ScaleTween( GameObject Go, float Duration, float StartScale, float EndScale, RealTimeSince Started );

	private static readonly List<ScaleTween> activeTweens = new();

	private static void AnimateAndDestroy( GameObject go, float durationSeconds, float startScale, float endScale )
	{
		if ( !go.IsValid() ) return;
		go.WorldScale = Vector3.One * startScale;
		activeTweens.Add( new ScaleTween( go, durationSeconds, startScale, endScale, 0f ) );
		_ = DestroyAfterAsync( go, durationSeconds );
	}

	private static void TickScaleTweens()
	{
		for ( int i = activeTweens.Count - 1; i >= 0; i-- )
		{
			var t = activeTweens[i];
			if ( !t.Go.IsValid() || t.Started > t.Duration )
			{
				activeTweens.RemoveAt( i );
				continue;
			}
			var frac = Math.Clamp( (float)t.Started / t.Duration, 0f, 1f );
			t.Go.WorldScale = Vector3.One * MathX.Lerp( t.StartScale, t.EndScale, frac );
		}
	}
}
