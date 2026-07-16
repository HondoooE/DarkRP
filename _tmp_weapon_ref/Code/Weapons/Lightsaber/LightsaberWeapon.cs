using Sandbox.Citizen;
using Sandbox.Rendering;
using Sandbox.UI;
using System.Collections.Generic;
using System.Linq;

/// <summary>
/// Jedi/Sith lightsaber. Ignitable blade, cycleable LMB abilities (Strike, Force Push, Pull, Jump + Heal for Jedi / Lightning for Sith), RMB-hold Deflect.
/// Blade color resolves from owner's job (jedi=blue, sith=red). All visual effects broadcast via LightsaberBladeController for dedicated-server reliability.
/// </summary>
public sealed class LightsaberWeapon : BaseCarryable
{
	public const string DamageTag = "lightsaber";

	// --- Strike ---
	public const float StrikeRange = 90f;
	public const float StrikeRadius = 14f;
	public const float StrikeDamage = 55f;
	public const float StrikeHeadshotDamage = 85f;
	public const float StrikeHitCooldown = 0.8f;
	public const float StrikeMissCooldown = 0.8f;

	// --- Push ---
	public const float PushCostEnergy = 30f;
	public const float PushCooldown = 2.5f;
	public const float PushRange = 700f;
	public const float PushConeDot = 0.707f;
	public const float PushPlayerDamage = 15f;
	public const float PushPlayerVerticalImpulse = 600f;
	public const float PushPlayerHorizontalImpulse = 1100f;
	public const float PushPropImpulseScale = 900f;
	public const float PushMaxPropSpeed = 900f;

	// --- Pull ---
	public const float PullCostEnergy = 30f;
	public const float PullCooldown = 2.5f;
	public const float PullRange = 900f;
	public const float PullPlayerImpulse = 1100f;
	public const float PullPropImpulseScale = 750f;

	// --- Jump ---
	public const float JumpCostEnergy = 20f;
	public const float JumpCooldown = 3f;
	public const float JumpUpwardImpulse = 1000f;
	public const float JumpForwardImpulse = 700f;
	public const float JumpFallSuppressSeconds = 4f;

	// --- Deflect ---
	public const float DeflectChance = 0.70f;
	public const float DeflectConeDot = 0.6f;

	// --- Heal (Jedi only) ---
	public const float HealCostEnergy = 40f;
	public const float HealCooldown = 6f;
	public const float HealAmount = 25f;
	public const float HealMaxHp = 100f;

	// --- Lightning (Sith only) ---
	public const float LightningCostEnergy = 40f;
	public const float LightningCooldown = 5f;
	public const float LightningRange = 900f;
	public const float LightningDuration = 2f;
	public const float LightningTickDamage = 12f;
	public const float LightningTickInterval = 0.5f;
	// Dot-product threshold for the forward damage cone. ~0.9 ≈ 26° half-angle — narrow enough
	// to feel like a directed beam, wide enough that a distant target isn't pixel-perfect.
	public const float LightningConeDot = 0.9f;

	// --- Saber Lock ---
	public const float SaberLockWindow = 0.25f;
	public const float SaberLockStunSeconds = 0.5f;

	// --- Colors ---
	public static Color JediBladeColor => Color.Parse( "#33CCFF" ) ?? Color.Blue;
	public static Color SithBladeColor => Color.Parse( "#FF2222" ) ?? Color.Red;

	/// <summary>
	/// Available LMB abilities cycled via the <c>lightsaber_cycle</c> keybind (default: C).
	/// </summary>
	public enum ForceAbility
	{
		Strike,
		Push,
		Pull,
		Jump,
		Heal,        // Jedi only
		Lightning,   // Sith only
	}

	// --- Sync State ---
	[Sync] public int AbilityIndex { get; set; }

	// Blade state — use broadcast-synced fields, NOT [Sync] (weapon is client-owned; constraint #41).
	public bool IsBladeOn { get; set; }
	public Color BladeColor { get; set; } = JediBladeColor;

	// --- Per-instance cooldown timers (host-authoritative) ---
	private RealTimeSince timeSinceStrike = 100f;
	private float currentStrikeCooldown = 0f;
	private RealTimeSince timeSincePush = 100f;
	private RealTimeSince timeSincePull = 100f;
	private RealTimeSince timeSinceJump = 100f;
	private RealTimeSince timeSinceHeal = 100f;
	private RealTimeSince timeSinceLightning = 100f;
	private RealTimeSince timeSinceToggle = 100f;

	// --- Deflect state (local; synced to host via RPC) ---
	private bool isDeflectingLocal;

	// --- Lightning channel state (host-tracked) ---
	private bool isChannelingLightning;
	private RealTimeSince timeSinceLightningStart = 100f;
	private RealTimeSince timeSinceLightningTick = 0f;

	// --- Saber lock tracking (static, cross-weapon) ---
	private static readonly Dictionary<long, RealTimeSince> lastStrikeByPlayer = new();

	// --- HUD state ---
	public static LightsaberWeapon LocalActive { get; private set; }
	public static RealTimeSince LocalTimeSinceCycle { get; private set; } = 100f;
	public const float CycleHudShowDuration = 2.5f;
	public const float AbilityCycleBarVisibleSeconds = CycleHudShowDuration;

	// --- Ability metadata (used by ForceEnergyHud + LightsaberCycleBar) ---

	public record AbilityState( string Id, string Name, string Abbrev, string Icon, string ColorHex, float Cooldown, bool IsSelected );

	public string CurrentAbilityName => AbilityLabel( GetCurrentAbility() );
	public string CurrentAbilityIcon => GetAbilityIcon( GetCurrentAbility() );
	public Color CurrentAbilityColor => GetAbilityColor( GetCurrentAbility() );
	public float CurrentAbilityCooldown => GetAbilityCooldownRemaining( GetCurrentAbility() );

	public IReadOnlyList<AbilityState> GetAllAbilityStates()
	{
		var abilities = GetAbilitiesForOwner();
		var list = new List<AbilityState>( abilities.Count );
		for ( int i = 0; i < abilities.Count; i++ )
		{
			var a = abilities[i];
			list.Add( new AbilityState(
				a.ToString().ToLowerInvariant(),
				AbilityLabel( a ),
				GetAbilityAbbrev( a ),
				GetAbilityIcon( a ),
				GetAbilityColor( a ).Hex,
				GetAbilityCooldownRemaining( a ),
				i == AbilityIndex
			) );
		}
		return list;
	}

	public static string GetAbilityIcon( ForceAbility a ) => a switch
	{
		ForceAbility.Strike => "sports_martial_arts",
		ForceAbility.Push => "open_in_full",
		ForceAbility.Pull => "close_fullscreen",
		ForceAbility.Jump => "arrow_upward",
		ForceAbility.Heal => "healing",
		ForceAbility.Lightning => "flash_on",
		_ => "auto_fix_high",
	};

	public static string GetAbilityAbbrev( ForceAbility a ) => a switch
	{
		ForceAbility.Strike => "ST",
		ForceAbility.Push => "PS",
		ForceAbility.Pull => "PL",
		ForceAbility.Jump => "JP",
		ForceAbility.Heal => "HL",
		ForceAbility.Lightning => "LN",
		_ => "??",
	};

	public Color GetAbilityColor( ForceAbility a )
	{
		// Strike adopts blade color (jedi blue / sith red); other abilities have their own theme.
		return a switch
		{
			ForceAbility.Strike => IsOwnerSith() ? SithBladeColor : JediBladeColor,
			ForceAbility.Push => new Color( 0.5f, 0.7f, 1f ),
			ForceAbility.Pull => new Color( 0.4f, 0.9f, 1f ),
			ForceAbility.Jump => new Color( 0.85f, 0.85f, 1f ),
			ForceAbility.Heal => new Color( 0.3f, 1f, 0.4f ),
			ForceAbility.Lightning => new Color( 1f, 0.85f, 0.3f ),
			_ => Color.White,
		};
	}

	public float GetAbilityCooldownRemaining( ForceAbility a )
	{
		float elapsed, total;
		switch ( a )
		{
			case ForceAbility.Strike: elapsed = timeSinceStrike; total = currentStrikeCooldown; break;
			case ForceAbility.Push: elapsed = timeSincePush; total = PushCooldown; break;
			case ForceAbility.Pull: elapsed = timeSincePull; total = PullCooldown; break;
			case ForceAbility.Jump: elapsed = timeSinceJump; total = JumpCooldown; break;
			case ForceAbility.Heal: elapsed = timeSinceHeal; total = HealCooldown; break;
			case ForceAbility.Lightning: elapsed = timeSinceLightning; total = LightningCooldown; break;
			default: return 0f;
		}
		var remaining = total - elapsed;
		return remaining > 0f ? remaining : 0f;
	}

	// --- Model tracking (prevents prefab's default LS_close from animating on fresh viewmodel/worldmodel) ---
	private GameObject trackedViewModel;
	private GameObject trackedWorldModel;
	private bool needsViewModelSnap;
	private bool needsWorldModelSnap;


	public override IReadOnlyList<(string Action, string Label)> ControlHints => new[]
	{
		("attack1", "Use Ability"),
		("attack2", "Deflect"),
		("reload", "Ignite / Extinguish"),
		("lightsaber_cycle", "Cycle Ability"),
	};

	public LightsaberWeapon()
	{
		HoldType = CitizenAnimationHelper.HoldTypes.Swing;
	}

	// --- Equip / Holster ---

	public override void OnEquipped( Player player )
	{
		base.OnEquipped( player );

		// Disguise-system fake lightsabers stay un-ignited. The blade-ignite RPC tracks state
		// in a static dictionary keyed on steamId and broadcasts a PointLight on the hand bone;
		// since fakes are torn down via direct GameObject.Destroy (no OnHolstered), we'd leak
		// the light if we ignited here. The lightsaber model itself still shows on the hand,
		// just without the glowing blade — acceptable RP fidelity.
		if ( IsFake )
			return;

		ResolveBladeColorFromJob();

		if ( player.IsValid() && player.IsLocalPlayer )
			LocalActive = this;

		if ( !IsBladeOn )
			SetBladeIgnited( true, localRequested: true );
	}

	public override void OnHolstered( Player player )
	{
		base.OnHolstered( player );

		if ( LocalActive == this )
			LocalActive = null;

		if ( isDeflectingLocal )
		{
			isDeflectingLocal = false;
			RequestSetDeflecting( false );
		}

		if ( IsBladeOn )
			SetBladeIgnited( false, localRequested: true );
	}

	protected override void OnDisabled()
	{
		base.OnDisabled();
		if ( LocalActive == this )
			LocalActive = null;
	}

	// --- Blade color resolution ---

	public void ResolveBladeColorFromJob()
	{
		var jobId = GetOwnerJobId();
		BladeColor = jobId == "sith" ? SithBladeColor : JediBladeColor;
	}

	private string GetOwnerJobId()
	{
		if ( !Owner.IsValid() ) return "";
		return Owner.PlayerData?.JobId ?? "";
	}

	private bool IsOwnerJediOrSith()
	{
		var jobId = GetOwnerJobId();
		return jobId is "jedi" or "sith";
	}

	public bool IsOwnerJedi() => GetOwnerJobId() == "jedi";
	public bool IsOwnerSith() => GetOwnerJobId() == "sith";

	// --- Input / Control ---

	public override void OnControl( Player player )
	{
		var menuOpen = MainMenu.IsOpen || StaffMenu.IsOpen || SpawnMenuHost.IsOpen
			|| PocketInventory.IsOpen || Sandbox.UI.Chat.IsOpen;
		if ( menuOpen ) return;

		if ( !player.IsValid() || player.IsIncapacitated || !IsOwnerJediOrSith() )
			return;

		// R toggles blade
		if ( Input.Pressed( "reload" ) && timeSinceToggle > 0.2f )
		{
			timeSinceToggle = 0;
			SetBladeIgnited( !IsBladeOn, localRequested: true );
		}

		// C key cycles abilities (rebound from scroll wheel)
		HandleAbilityCycle( player );

		if ( !IsBladeOn ) return;

		// LMB casts the currently-selected ability
		if ( Input.Pressed( "attack1" ) )
		{
			CastSelectedAbility( player );
		}

		// RMB hold: Deflect
		var rmb = Input.Down( "attack2" );
		if ( rmb != isDeflectingLocal )
		{
			isDeflectingLocal = rmb;
			RequestSetDeflecting( rmb );
		}
	}

	// --- Ability cycling ---

	private void HandleAbilityCycle( Player player )
	{
		if ( player is null || !player.IsLocalPlayer ) return;

		var abilities = GetAbilitiesForOwner();
		if ( abilities.Count == 0 ) return;

		if ( !Input.Pressed( "lightsaber_cycle" ) ) return;

		var idx = AbilityIndex + 1;
		idx = ((idx % abilities.Count) + abilities.Count) % abilities.Count;
		AbilityIndex = idx;

		LocalTimeSinceCycle = 0;
	}

	public List<ForceAbility> GetAbilitiesForOwner()
	{
		var list = new List<ForceAbility> { ForceAbility.Strike, ForceAbility.Push, ForceAbility.Pull, ForceAbility.Jump };
		if ( IsOwnerJedi() ) list.Add( ForceAbility.Heal );
		if ( IsOwnerSith() ) list.Add( ForceAbility.Lightning );
		return list;
	}

	public ForceAbility GetCurrentAbility()
	{
		var list = GetAbilitiesForOwner();
		if ( list.Count == 0 ) return ForceAbility.Strike;
		var idx = ((AbilityIndex % list.Count) + list.Count) % list.Count;
		return list[idx];
	}

	public static string AbilityLabel( ForceAbility a ) => a switch
	{
		ForceAbility.Strike => "STRIKE",
		ForceAbility.Push => "FORCE PUSH",
		ForceAbility.Pull => "FORCE PULL",
		ForceAbility.Jump => "FORCE JUMP",
		ForceAbility.Heal => "FORCE HEAL",
		ForceAbility.Lightning => "FORCE LIGHTNING",
		_ => a.ToString().ToUpperInvariant(),
	};

	private void CastSelectedAbility( Player player )
	{
		var ability = GetCurrentAbility();
		switch ( ability )
		{
			case ForceAbility.Strike: TryStrike( player ); break;
			case ForceAbility.Push: TryCastPush( player ); break;
			case ForceAbility.Pull: TryCastPull( player ); break;
			case ForceAbility.Jump: TryCastJump( player ); break;
			case ForceAbility.Heal: TryCastHeal( player ); break;
			case ForceAbility.Lightning: TryCastLightning( player ); break;
		}
	}

	// --- Strike ---

	private void TryStrike( Player player )
	{
		if ( timeSinceStrike < currentStrikeCooldown ) { LightsaberBladeController.PlayLocalDenied(); return; }
		if ( !player.Controller.IsValid() ) return;

		var eyes = player.EyeTransform;
		var tr = Scene.Trace.Ray( eyes.Position + eyes.Rotation.Forward * 10f, eyes.Position + eyes.Rotation.Forward * StrikeRange )
			.IgnoreGameObjectHierarchy( player.GameObject )
			.WithoutTags( "playercontroller" )
			.Radius( StrikeRadius )
			.UseHitboxes()
			.Run();

		timeSinceStrike = 0f;
		currentStrikeCooldown = tr.Hit ? StrikeHitCooldown : StrikeMissCooldown;

		var attackerSteamId = (long)(Network.Owner?.SteamId ?? 0);
		LightsaberBladeController.RequestStrikeEffect( attackerSteamId, tr.EndPosition, tr.Hit );

		// Camera feedback
		if ( player.Controller.IsValid() && !player.Controller.ThirdPerson && player.IsLocalPlayer )
		{
			new Sandbox.CameraNoise.Punch( new Vector3( Random.Shared.Float( -8, -12 ), Random.Shared.Float( -6, 6 ), 0 ), 1.0f, 3, 0.5f );
			new Sandbox.CameraNoise.Shake( 0.3f, 1.0f );
		}

		if ( !tr.Hit ) return;

		var victimPlayer = tr.GameObject?.GetComponentInParent<Player>();
		RequestApplyStrike( attackerSteamId, victimPlayer.IsValid() ? victimPlayer.SteamId : 0L, tr.EndPosition, tr.Normal );
	}

	[Rpc.Host]
	private static void RequestApplyStrike( long attackerSteamId, long victimSteamId, Vector3 hitPos, Vector3 hitNormal )
	{
		var attacker = Player.FindBySteamId( attackerSteamId );
		if ( attacker is null ) return;

		// Saber-lock check
		if ( victimSteamId != 0 )
		{
			var victim = Player.FindBySteamId( victimSteamId );
			if ( victim is not null )
			{
				var victimJob = JobManager.Current?.GetPlayerJobId( victimSteamId ) ?? "";
				var attackerJob = JobManager.Current?.GetPlayerJobId( attackerSteamId ) ?? "";
				bool bothForce = (victimJob is "jedi" or "sith") && (attackerJob is "jedi" or "sith");

				if ( bothForce && lastStrikeByPlayer.TryGetValue( victimSteamId, out var victimLast ) && victimLast < SaberLockWindow )
				{
					var mid = (attacker.WorldPosition + victim.WorldPosition) * 0.5f;
					LightsaberBladeController.BroadcastSaberLock( mid );
					attacker.ApplySaberLockStun();
					victim.ApplySaberLockStun();
					lastStrikeByPlayer[attackerSteamId] = 100f;
					lastStrikeByPlayer[victimSteamId] = 100f;
					return;
				}
			}
		}

		// Apply damage
		if ( victimSteamId != 0 )
		{
			var victim = Player.FindBySteamId( victimSteamId );
			if ( victim is not null )
			{
				var isHead = hitPos.z > victim.WorldPosition.z + 60f;
				var dmg = new DamageInfo( isHead ? StrikeHeadshotDamage : StrikeDamage, attacker.GameObject, null );
				dmg.Position = hitPos;
				dmg.Origin = attacker.WorldPosition;
				dmg.Tags.Add( DamageTag );
				dmg.Tags.Add( "melee" );
				victim.OnDamage( dmg );
			}
		}

		lastStrikeByPlayer[attackerSteamId] = 0f;
	}

	// --- Force Push ---

	private void TryCastPush( Player player )
	{
		if ( timeSincePush < PushCooldown ) { LightsaberBladeController.PlayLocalDenied(); return; }
		if ( !player.HasForceEnergy( PushCostEnergy ) ) { LightsaberBladeController.PlayLocalDenied(); return; }

		var eyes = player.EyeTransform;
		timeSincePush = 0;
		RequestCastPush( (long)(Network.Owner?.SteamId ?? 0), eyes.Position, eyes.Rotation.Forward );
	}

	[Rpc.Host]
	private static void RequestCastPush( long casterSteamId, Vector3 origin, Vector3 forward )
	{
		var caster = Player.FindBySteamId( casterSteamId );
		if ( caster is null ) return;
		if ( !caster.ConsumeForceEnergy( PushCostEnergy ) ) return;

		LightsaberBladeController.BroadcastPushEffect( casterSteamId, origin );

		foreach ( var other in Game.ActiveScene?.GetAllComponents<Player>() ?? Enumerable.Empty<Player>() )
		{
			if ( !other.IsValid() || other == caster ) continue;
			var delta = other.WorldPosition - origin;
			var dist = delta.Length;
			if ( dist < 1f || dist > PushRange ) continue;
			var dir = delta.Normal;
			if ( Vector3.Dot( dir, forward ) < PushConeDot ) continue;

			if ( other.Controller.IsValid() )
			{
				var impulse = (dir * PushPlayerHorizontalImpulse) + (Vector3.Up * PushPlayerVerticalImpulse);

				// Owner-authoritative physics — host write to PlayerController.Jump on a
				// non-host victim is silently overridden on dedicated servers (#41).
				var victimOwner = other.Network?.Owner;
				if ( victimOwner != null )
				{
					using ( Rpc.FilterInclude( victimOwner ) )
						BroadcastApplyJumpVelocity( impulse );
				}
				else
				{
					other.Controller.Jump( impulse );
				}
			}

			var dmg = new DamageInfo( PushPlayerDamage, caster.GameObject, null );
			dmg.Position = other.WorldPosition;
			dmg.Origin = origin;
			dmg.Tags.Add( DamageTag );
			dmg.Tags.Add( "force_push" );
			other.OnDamage( dmg );
		}

		foreach ( var body in Game.ActiveScene?.GetAllComponents<Rigidbody>() ?? Enumerable.Empty<Rigidbody>() )
		{
			if ( !body.IsValid() ) continue;
			if ( body.GameObject.Tags.Has( "player" ) ) continue;
			var delta = body.WorldPosition - origin;
			var dist = delta.Length;
			if ( dist < 1f || dist > PushRange ) continue;
			var dir = delta.Normal;
			if ( Vector3.Dot( dir, forward ) < PushConeDot ) continue;

			var mass = body.PhysicsBody?.Mass ?? 1f;
			var speedCap = PushMaxPropSpeed;
			var desiredImpulse = dir * mass * PushPropImpulseScale;
			var resultingSpeed = desiredImpulse.Length / MathF.Max( 0.01f, mass );
			if ( resultingSpeed > speedCap )
				desiredImpulse = dir * mass * speedCap;
			body.ApplyImpulse( desiredImpulse );
		}
	}

	// --- Force Pull ---

	private void TryCastPull( Player player )
	{
		if ( timeSincePull < PullCooldown ) { LightsaberBladeController.PlayLocalDenied(); return; }
		if ( !player.HasForceEnergy( PullCostEnergy ) ) { LightsaberBladeController.PlayLocalDenied(); return; }

		var eyes = player.EyeTransform;
		timeSincePull = 0;
		RequestCastPull( (long)(Network.Owner?.SteamId ?? 0), eyes.Position, eyes.Rotation.Forward );
	}

	[Rpc.Host]
	private static void RequestCastPull( long casterSteamId, Vector3 origin, Vector3 forward )
	{
		var caster = Player.FindBySteamId( casterSteamId );
		if ( caster is null ) return;
		if ( !caster.ConsumeForceEnergy( PullCostEnergy ) ) return;

		// Pull was previously a hitbox raycast that often missed against animated player
		// rigs (the ray fell between hitboxes during run cycles). Switch to the same
		// proximity + cone scan Force Push uses, but with a tighter cone so it still
		// targets the player you're aiming at, and pick the single closest match.
		Player closestPlayer = null;
		float closestPlayerDist = float.MaxValue;
		foreach ( var other in Game.ActiveScene?.GetAllComponents<Player>() ?? Enumerable.Empty<Player>() )
		{
			if ( !other.IsValid() || other == caster ) continue;
			var delta = other.WorldPosition - origin;
			var dist = delta.Length;
			if ( dist < 1f || dist > PullRange ) continue;
			var dir = delta.Normal;
			// Tighter cone than push (must aim more precisely at a target to pull)
			if ( Vector3.Dot( dir, forward ) < 0.85f ) continue;
			if ( dist < closestPlayerDist )
			{
				closestPlayerDist = dist;
				closestPlayer = other;
			}
		}

		if ( closestPlayer != null )
		{
			LightsaberBladeController.BroadcastPullTendril( casterSteamId, origin, closestPlayer.WorldPosition );

			var dirToCaster = (caster.WorldPosition - closestPlayer.WorldPosition).Normal;
			var velocity = dirToCaster * PullPlayerImpulse + Vector3.Up * 150f;

			// Owner-authoritative physics — route the velocity application to the
			// victim's owner so their PlayerController accepts it (#41).
			var victimOwner = closestPlayer.Network?.Owner;
			if ( victimOwner != null )
			{
				using ( Rpc.FilterInclude( victimOwner ) )
					BroadcastApplyJumpVelocity( velocity );
			}
			else if ( closestPlayer.Controller.IsValid() )
			{
				closestPlayer.Controller.Jump( velocity );
			}
			return;
		}

		// No player in range — fall back to a prop raycast so you can still tug
		// crates/barrels around.
		var tr = Game.ActiveScene.Trace.Ray( origin + forward * 10f, origin + forward * PullRange )
			.IgnoreGameObjectHierarchy( caster.GameObject )
			.WithoutTags( "playercontroller", "player" )
			.Run();

		if ( !tr.Hit ) return;

		LightsaberBladeController.BroadcastPullTendril( casterSteamId, origin, tr.EndPosition );

		var rb = tr.GameObject?.GetComponentInParent<Rigidbody>();
		if ( rb.IsValid() )
		{
			var dirToCaster = (caster.WorldPosition - rb.WorldPosition).Normal;
			var mass = rb.PhysicsBody?.Mass ?? 1f;
			rb.ApplyImpulse( dirToCaster * mass * PullPropImpulseScale );
		}
	}

	// --- Force Jump ---

	private void TryCastJump( Player player )
	{
		if ( timeSinceJump < JumpCooldown ) { LightsaberBladeController.PlayLocalDenied(); return; }
		if ( !player.HasForceEnergy( JumpCostEnergy ) ) { LightsaberBladeController.PlayLocalDenied(); return; }

		var eyes = player.EyeTransform;
		timeSinceJump = 0;
		var horizontalForward = eyes.Rotation.Forward;
		horizontalForward.z = 0;
		horizontalForward = horizontalForward.Normal;
		RequestCastJump( (long)(Network.Owner?.SteamId ?? 0), horizontalForward );
	}

	[Rpc.Host]
	private static void RequestCastJump( long casterSteamId, Vector3 forwardHorizontal )
	{
		var caster = Player.FindBySteamId( casterSteamId );
		if ( caster is null ) return;
		if ( !caster.ConsumeForceEnergy( JumpCostEnergy ) ) return;

		// Player physics is owner-authoritative. Host writes to PlayerController.Jump are
		// silently overridden by the owner client on dedicated servers (see CLAUDE.md #41).
		// Route the impulse to the owner client so they apply Jump in their own frame.
		var ownerConn = caster.Network?.Owner;
		var velocity = forwardHorizontal * JumpForwardImpulse + Vector3.Up * JumpUpwardImpulse;
		if ( ownerConn != null )
		{
			using ( Rpc.FilterInclude( ownerConn ) )
				BroadcastApplyJumpVelocity( velocity );
		}
		else if ( caster.Controller.IsValid() )
		{
			// No owner (host-controlled in listen-server / singleplayer) — apply locally.
			caster.Controller.Jump( velocity );
		}

		caster.MarkForceJumpUsed();
		LightsaberBladeController.BroadcastJumpBurst( casterSteamId, caster.WorldPosition );
	}

	[Rpc.Broadcast]
	private static void BroadcastApplyJumpVelocity( Vector3 velocity )
	{
		// Runs only on the filtered client (the caster's owner). They apply Jump locally
		// so their PlayerController accepts the velocity in its own authoritative frame.
		var local = Player.FindLocalPlayer();
		if ( local == null || !local.IsLocalPlayer ) return;
		if ( !local.Controller.IsValid() ) return;
		local.Controller.Jump( velocity );
	}

	// --- Force Heal (Jedi only) ---

	private void TryCastHeal( Player player )
	{
		if ( !IsOwnerJedi() ) return;
		if ( timeSinceHeal < HealCooldown ) { LightsaberBladeController.PlayLocalDenied(); return; }
		if ( !player.HasForceEnergy( HealCostEnergy ) ) { LightsaberBladeController.PlayLocalDenied(); return; }

		// If the Jedi is aiming at a dying ally, channel Force into a revive
		// instead of a self-heal. Falls through to the self-heal path when no
		// valid revive target is in view. Same eye-trace + cone pattern the
		// medkit uses, with a slightly longer reach to fit the "Force pull"
		// flavour (200u vs medkit's 150u).
		var dying = FindDyingTarget( player );
		if ( dying != null )
		{
			timeSinceHeal = 0;
			RequestCastRevive( (long)(Network.Owner?.SteamId ?? 0), dying.OwnerSteamId );
			return;
		}

		if ( player.Health >= HealMaxHp )
		{
			Notices.AddNotice( "You are at full health." );
			return;
		}

		timeSinceHeal = 0;
		RequestCastHeal( (long)(Network.Owner?.SteamId ?? 0) );
	}

	[Rpc.Host]
	private static void RequestCastHeal( long casterSteamId )
	{
		var caster = Player.FindBySteamId( casterSteamId );
		if ( caster is null ) return;
		var casterJob = JobManager.Current?.GetPlayerJobId( casterSteamId ) ?? "";
		if ( casterJob != "jedi" ) return;
		if ( !caster.ConsumeForceEnergy( HealCostEnergy ) ) return;

		caster.Health = MathF.Min( HealMaxHp, caster.Health + HealAmount );
		LightsaberBladeController.BroadcastHealGlow( casterSteamId, caster.WorldPosition );
	}

	/// <summary>
	/// Host-side revive triggered by a Jedi's Force Heal when they have a dying
	/// ally in their crosshair. Mirrors `MedkitWeapon.RequestRevive`'s gating
	/// (target must still be in the dying phase + revivable), but consumes
	/// Force energy instead of medkit ammo. Plays the lightsaber heal glow
	/// rather than the medkit beep so the Jedi flavour comes through. Quest
	/// progress credits the Jedi caster the same as a paramedic revive.
	/// </summary>
	[Rpc.Host]
	private static void RequestCastRevive( long casterSteamId, long targetSteamId )
	{
		var caster = Player.FindBySteamId( casterSteamId );
		if ( caster is null ) return;

		var casterJob = JobManager.Current?.GetPlayerJobId( casterSteamId ) ?? "";
		if ( casterJob != "jedi" ) return;

		var observer = Game.ActiveScene.GetAllComponents<PlayerObserver>()
			.FirstOrDefault( o => o.Network?.Owner != null && (long)o.Network.Owner.SteamId == targetSteamId );
		if ( observer == null ) return;

		var corpse = Game.ActiveScene.GetAllComponents<DeathCameraTarget>()
			.FirstOrDefault( c => c.OwnerSteamId == targetSteamId );

		// Must still be in the dying (revivable) phase. Same gating the medkit
		// uses — no reviving fully-dead corpses, no reviving non-revivable
		// targets (e.g. terrorists).
		if ( corpse != null && !corpse.IsDyingPhase ) return;
		if ( corpse != null && !corpse.CanBeRevived ) return;

		// Only consume energy after all preconditions pass — otherwise a Jedi
		// who flicked LMB at a non-revivable target would lose 40 energy for
		// nothing.
		if ( !caster.ConsumeForceEnergy( HealCostEnergy ) ) return;

		observer.ReviveByHost();

		// Force-heal sound + green glow at the corpse's last position. Skipping
		// MedkitWeapon.BroadcastReviveComplete intentionally — that path plays
		// the medkit beep, which doesn't fit a Jedi revive. The paramedic arrow
		// auto-clears next frame via ParamedicArrow.Update when the
		// DeathCameraTarget dies with the revive, so no explicit ResolveRequest
		// is needed either.
		var effectPos = corpse?.WorldPosition ?? observer.WorldPosition;
		LightsaberBladeController.BroadcastHealGlow( targetSteamId, effectPos );

		// Quest hook — Jedi revive counts the same as a paramedic revive.
		QuestManager.Current?.OnPlayerRevived( casterSteamId );
	}

	/// <summary>
	/// Find a revivable dying ally the Jedi is looking at, using the same
	/// proximity + cone pattern as MedkitWeapon.FindDyingPlayer. Range bumped
	/// from 150u (medkit) to 200u to match the Force-reach flavour. Returns
	/// null if no revivable target is in view — caller falls back to self-heal.
	/// </summary>
	private DeathCameraTarget FindDyingTarget( Player player )
	{
		const float maxRange = 200f;
		const float minDot = 0.95f; // ~18 degree look cone

		var eyes = player.EyeTransform;
		DeathCameraTarget best = null;
		float bestDot = minDot;

		foreach ( var target in Scene.GetAllComponents<DeathCameraTarget>() )
		{
			if ( !target.IsValid() || !target.GameObject.IsValid() ) continue;
			if ( !target.IsDyingPhase ) continue;
			if ( !target.CanBeRevived ) continue;

			var toTarget = target.GameObject.GetBounds().Center - eyes.Position;
			if ( toTarget.Length > maxRange ) continue;

			var dot = Vector3.Dot( eyes.Forward, toTarget.Normal );
			if ( dot > bestDot )
			{
				bestDot = dot;
				best = target;
			}
		}

		return best;
	}

	// --- Force Lightning (Sith only) ---

	private void TryCastLightning( Player player )
	{
		if ( !IsOwnerSith() ) return;
		if ( timeSinceLightning < LightningCooldown ) { LightsaberBladeController.PlayLocalDenied(); return; }
		if ( !player.HasForceEnergy( LightningCostEnergy ) ) { LightsaberBladeController.PlayLocalDenied(); return; }

		timeSinceLightning = 0;
		RequestStartLightning( (long)(Network.Owner?.SteamId ?? 0) );
	}

	[Rpc.Host]
	private static void RequestStartLightning( long casterSteamId )
	{
		var caster = Player.FindBySteamId( casterSteamId );
		if ( caster is null ) return;
		var casterJob = JobManager.Current?.GetPlayerJobId( casterSteamId ) ?? "";
		if ( casterJob != "sith" ) return;
		if ( !caster.ConsumeForceEnergy( LightningCostEnergy ) ) return;

		var weapon = caster.Components.GetAll<LightsaberWeapon>( FindMode.EverythingInSelfAndDescendants ).FirstOrDefault();
		if ( weapon is null ) return;

		weapon.isChannelingLightning = true;
		weapon.timeSinceLightningStart = 0;
		weapon.timeSinceLightningTick = 0;

		LightsaberBladeController.BroadcastLightningStart( casterSteamId );
	}

	protected override void OnFixedUpdate()
	{
		base.OnFixedUpdate();
		if ( !Networking.IsHost ) return;

		TickLightning();
	}

	protected override void OnUpdate()
	{
		base.OnUpdate();

		if ( Application.IsDedicatedServer ) return;

		// When the viewmodel or worldmodel is recreated, its SkinnedModelRenderer starts at frame 0
		// of the prefab's default "LS_close" sequence — which visibly animates the blade closing.
		// Detect recreation and snap the sequence to its end frame so the blade appears instantly
		// in the correct static pose without replaying the close animation.
		if ( ViewModel != trackedViewModel )
		{
			trackedViewModel = ViewModel;
			needsViewModelSnap = ViewModel.IsValid();
		}
		if ( needsViewModelSnap && ViewModel.IsValid() && TrySnapBladeToState( ViewModel, IsBladeOn ) )
			needsViewModelSnap = false;

		if ( WorldModel != trackedWorldModel )
		{
			trackedWorldModel = WorldModel;
			needsWorldModelSnap = WorldModel.IsValid();
		}
		if ( needsWorldModelSnap && WorldModel.IsValid() && TrySnapBladeToState( WorldModel, IsBladeOn ) )
			needsWorldModelSnap = false;
	}

	/// <summary>
	/// Applies the correct blade sequence to a freshly-created viewmodel/worldmodel so we
	/// don't visibly play the prefab's default "LS_close" animation. When the blade should
	/// be on, plays LS_open from frame 0 so you see the ignite animation; when off, snaps
	/// to the LS_close end pose (static closed) with no animation. Returns false if the
	/// SceneModel isn't initialized yet — caller should retry next frame.
	/// </summary>
	private static bool TrySnapBladeToState( GameObject root, bool on )
	{
		var saber = FindLightsaberRenderer( root );
		if ( !saber.IsValid() || !saber.SceneModel.IsValid() ) return false;

		saber.UseAnimGraph = false;
		saber.Sequence.Name = on ? "LS_open" : "LS_close";
		saber.Sequence.Looping = false;
		saber.Sequence.Blending = false;

		var duration = saber.Sequence.Duration;
		if ( duration <= 0f ) return false;

		// Blade on → animate open from the start. Blade off → snap to the end of LS_close (static closed).
		saber.Sequence.Time = on ? 0f : duration;
		return true;
	}


	private void TickLightning()
	{
		if ( !isChannelingLightning ) return;
		if ( timeSinceLightningStart > LightningDuration ) { isChannelingLightning = false; return; }

		var caster = Owner;
		if ( !caster.IsValid() ) { isChannelingLightning = false; return; }

		if ( timeSinceLightningTick < LightningTickInterval ) return;
		timeSinceLightningTick = 0;

		// Scan all players each tick, damage anyone inside the forward cone with line of sight.
		var eyes = caster.EyeTransform;
		var origin = eyes.Position;
		var forward = eyes.Rotation.Forward;

		foreach ( var other in Game.ActiveScene?.GetAllComponents<Player>() ?? Enumerable.Empty<Player>() )
		{
			if ( !other.IsValid() || other == caster ) continue;

			var aimPoint = other.WorldPosition + Vector3.Up * 30f;
			var delta = aimPoint - origin;
			var dist = delta.Length;
			if ( dist < 1f || dist > LightningRange ) continue;
			if ( Vector3.Dot( delta.Normal, forward ) < LightningConeDot ) continue;

			var tr = Scene.Trace.Ray( origin, aimPoint )
				.IgnoreGameObjectHierarchy( caster.GameObject )
				.WithoutTags( "playercontroller" )
				.Run();
			if ( tr.Hit && tr.GameObject?.GetComponentInParent<Player>() != other ) continue;

			var dmg = new DamageInfo( LightningTickDamage, caster.GameObject, GameObject );
			dmg.Position = other.WorldPosition;
			dmg.Origin = caster.WorldPosition;
			dmg.Tags.Add( DamageTag );
			dmg.Tags.Add( "lightning" );
			other.OnDamage( dmg );
		}
	}

	// --- Deflect ---

	[Rpc.Host]
	private void RequestSetDeflecting( bool active )
	{
		var steamId = (long)Rpc.Caller.SteamId;
		var owner = Player.FindBySteamId( steamId );
		if ( !owner.IsValid() ) return;

		owner.IsLightsaberDeflecting = active && IsBladeOn && (owner.ForceEnergy > 0f);
	}

	// --- Blade Ignite / Extinguish ---

	public void SetBladeIgnited( bool on, bool localRequested )
	{
		if ( localRequested && !Networking.IsHost )
		{
			var steamId = (long)(Network.Owner?.SteamId ?? 0);
			RequestBladeSetIgnited( steamId, on );
		}
		else if ( Networking.IsHost )
		{
			var steamId = (long)(Network.Owner?.SteamId ?? 0);
			LightsaberBladeController.BroadcastBladeState( steamId, on );
		}
		else
		{
			IsBladeOn = on;
		}
	}

	[Rpc.Host]
	private static void RequestBladeSetIgnited( long ownerSteamId, bool on )
	{
		LightsaberBladeController.BroadcastBladeState( ownerSteamId, on );
	}

	public void ApplyBladeState( bool on )
	{
		IsBladeOn = on;
		PlayBladeAnimation( on );
	}

	/// <summary>
	/// Play LS_open / LS_close sequence on the lightsaber's SkinnedModelRenderer for both
	/// the view model (first-person, local only) and world model (third-person, all clients).
	/// Must not rely on [Sync] — runs on each client based on the broadcasted ignite state.
	/// </summary>
	private void PlayBladeAnimation( bool on )
	{
		if ( Application.IsDedicatedServer ) return;

		var seqName = on ? "LS_open" : "LS_close";

		// First-person (local only): the lightsaber is nested under the viewmodel's hold_R bone.
		if ( ViewModel.IsValid() )
		{
			var vmSaber = FindLightsaberRenderer( ViewModel );
			ApplySequence( vmSaber, seqName );
		}

		// Third-person (all clients): the worldmodel's root IS the lightsaber model.
		if ( WorldModel.IsValid() )
		{
			var wmSaber = FindLightsaberRenderer( WorldModel );
			ApplySequence( wmSaber, seqName );
		}
	}

	private static SkinnedModelRenderer FindLightsaberRenderer( GameObject root )
	{
		if ( !root.IsValid() ) return null;

		foreach ( var r in root.GetComponentsInChildren<SkinnedModelRenderer>( true ) )
		{
			if ( !r.IsValid() ) continue;
			if ( r.GameObject.Name == "Lightsaber" ) return r;
			var modelName = r.Model?.ResourceName ?? r.Model?.Name ?? "";
			if ( modelName.Contains( "lightsaber", StringComparison.OrdinalIgnoreCase ) ) return r;
		}
		return null;
	}

	private static void ApplySequence( SkinnedModelRenderer renderer, string sequenceName )
	{
		if ( !renderer.IsValid() ) return;

		renderer.UseAnimGraph = false;
		renderer.Sequence.Name = sequenceName;
		renderer.Sequence.Looping = false;
		renderer.Sequence.Blending = false;
	}
}
