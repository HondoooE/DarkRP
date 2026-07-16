using Sandbox;
using Sandbox.Rendering;
using Sandbox.UI;

public sealed partial class Player
{
	[Sync( SyncFlags.FromHost )] public bool IsWeedHigh { get; set; }
	[Sync( SyncFlags.FromHost )] public TimeSince TimeSinceWeedHigh { get; set; }
	[Sync( SyncFlags.FromHost )] public float WeedHighDuration { get; set; }
	[Sync( SyncFlags.FromHost )] public float WeedHighHealRemaining { get; set; }
	[Sync( SyncFlags.FromHost )] public bool IsOverdosing { get; set; }

	private const int WeedVignetteSize = 512;
	private const float WeedVignetteInner = 0.25f;
	private const float WeedVignetteOuter = 1.0f;
	private const float WeedVignetteMaxAlpha = 0.65f;
	private static Texture weedVignetteTexture;
	private static SoundEvent cachedLaughSound;
	private static bool laughSoundLoadAttempted;
	private TimeSince timeSinceLastLaugh;

	public float GetWeedHighRemainingSeconds()
	{
		return IsWeedHigh
			? MathF.Max( 0f, WeedHighDuration - TimeSinceWeedHigh )
			: 0f;
	}

	public void ApplyWeedHigh( float durationSeconds, float healAmount )
	{
		if ( !Networking.IsHost )
			return;

		var newDuration = GetWeedHighRemainingSeconds() + Math.Max( 1f, durationSeconds );

		if ( newDuration > WeedDealerConstants.WeedHighMaxDurationSeconds )
		{
			newDuration = WeedDealerConstants.WeedHighMaxDurationSeconds;
			OnDamage( new DamageInfo( WeedDealerConstants.WeedOverdoseDamage, null, null ) );
			IsOverdosing = true;
			Notices.SendNotice( Network.Owner, "warning", Color.Orange, "You're overdosing.", 4 );
		}

		var wasHigh = IsWeedHigh;
		IsWeedHigh = true;
		WeedHighDuration = newDuration;
		TimeSinceWeedHigh = 0f;
		WeedHighHealRemaining = IsOverdosing
			? 0f
			: WeedHighHealRemaining + Math.Max( 0f, healAmount );

		if ( !wasHigh )
			BroadcastWeedConsumeShake( SteamId );
	}

	[Rpc.Broadcast]
	private static void BroadcastWeedConsumeShake( long steamId )
	{
		var player = Game.ActiveScene?.GetAllComponents<Player>()
			.FirstOrDefault( x => x.SteamId == steamId );
		if ( player is { IsLocalPlayer: true } )
			new Sandbox.CameraNoise.Shake( 1.5f, 0.6f );
	}

	private void UpdateWeedHighState()
	{
		if ( Networking.IsHost && IsWeedHigh )
		{
			if ( GetWeedHighRemainingSeconds() <= 0f )
			{
				IsWeedHigh = false;
				IsOverdosing = false;
				WeedHighDuration = 0f;
				WeedHighHealRemaining = 0f;
			}
			else if ( Health > 0f && WeedHighHealRemaining > 0f && !IsOverdosing )
			{
				var healRate = WeedDealerConstants.WeedHighHealAmount / WeedDealerConstants.WeedHighDurationSeconds;
				var heal = Math.Min( WeedHighHealRemaining, healRate * Time.Delta );
				var applied = Math.Min( heal, Math.Max( 0f, MaxHealth - Health ) );

				if ( applied > 0f )
				{
					Health = Math.Min( MaxHealth, Health + applied );
					WeedHighHealRemaining = Math.Max( 0f, WeedHighHealRemaining - applied );
				}
			}
		}

		ApplyWeedHighModelEffect();
		UpdateWeedLaughSound();
	}

	private void ApplyWeedHighModelEffect()
	{
		if ( !Controller.IsValid() || !Controller.Renderer.IsValid() )
			return;

		if ( !IsWeedHigh )
		{
			if ( Controller.Renderer.Tint != Color.White )
				Controller.Renderer.Tint = Color.White;

			return;
		}

		var pulse = MathF.Sin( (float)Time.Now * 2.5f ) * 0.5f + 0.5f;
		var greenBoost = MathX.Lerp( 0.2f, 0.5f, pulse );
		Controller.Renderer.Tint = new Color( 1f - greenBoost * 0.5f, 1f + greenBoost, 1f - greenBoost * 0.5f );
	}

	private void UpdateWeedLaughSound()
	{
		if ( !IsWeedHigh || timeSinceLastLaugh < WeedDealerConstants.WeedLaughIntervalSeconds )
			return;

		timeSinceLastLaugh = 0f;
		var laughSound = GetLaughSound();

		if ( laughSound is not null )
			Sound.Play( laughSound, WorldPosition );
	}

	private static SoundEvent GetLaughSound()
	{
		if ( laughSoundLoadAttempted )
			return cachedLaughSound;

		laughSoundLoadAttempted = true;
		cachedLaughSound = ResourceLibrary.Get<SoundEvent>( WeedDealerConstants.WeedLaughSoundPath );
		return cachedLaughSound;
	}

	private void ApplyWeedCameraEffects( CameraComponent camera )
	{
		if ( !IsLocalPlayer || !IsWeedHigh )
			return;

		var remaining = GetWeedHighRemainingSeconds();
		if ( remaining <= 0f )
			return;

		var normalized = Math.Clamp( remaining / Math.Max( 1f, WeedHighDuration ), 0f, 1f );
		var pulse = MathF.Sin( (float)Time.Now * 1.75f );
		var sway = MathF.Sin( (float)Time.Now * 0.9f );

		camera.FieldOfView += pulse * 5f * normalized;
		camera.WorldRotation *= new Angles( pulse * 1.2f * normalized, sway * 0.6f * normalized, sway * 2f * normalized ).ToRotation();
		DrawWeedVignette( normalized );
	}

	private void DrawWeedVignette( float normalized )
	{
		if ( Scene.Camera is null )
			return;

		weedVignetteTexture ??= CreateWeedVignetteTexture();

		var pulse = MathF.Sin( (float)Time.Now * 2f ) * 0.5f + 0.5f;
		var alpha = WeedVignetteMaxAlpha * normalized * MathX.Lerp( 0.7f, 1f, pulse );
		if ( alpha <= 0.01f )
			return;

		var hud = Scene.Camera.Hud;
		hud.SetBlendMode( BlendMode.Normal );
		hud.DrawTexture( weedVignetteTexture, new Rect( 0, Screen.Size ), Color.White.WithAlpha( alpha ) );
	}

	private static Texture CreateWeedVignetteTexture()
	{
		var pixels = new byte[WeedVignetteSize * WeedVignetteSize * 4];

		for ( var y = 0; y < WeedVignetteSize; y++ )
		{
			for ( var x = 0; x < WeedVignetteSize; x++ )
			{
				var nx = (x / (float)(WeedVignetteSize - 1)) * 2f - 1f;
				var ny = (y / (float)(WeedVignetteSize - 1)) * 2f - 1f;
				var dist = MathF.Sqrt( nx * nx + ny * ny );
				var t = Math.Clamp( (dist - WeedVignetteInner) / (WeedVignetteOuter - WeedVignetteInner), 0f, 1f );
				var a = t * t * (3f - 2f * t);
				var index = (y * WeedVignetteSize + x) * 4;

				pixels[index + 0] = 30;
				pixels[index + 1] = 160;
				pixels[index + 2] = 40;
				pixels[index + 3] = (byte)(a * 255);
			}
		}

		return Texture.Create( WeedVignetteSize, WeedVignetteSize )
			.WithData( pixels )
			.Finish();
	}
}
