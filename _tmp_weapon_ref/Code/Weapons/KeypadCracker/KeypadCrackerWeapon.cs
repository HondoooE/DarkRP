using Sandbox.Rendering;

namespace Sandbox;

/// <summary>
/// Thief-exclusive tool that cracks keypads using an Among Us-style memory game.
/// Left-click while looking at a keypad to start. A 3x3 keypad overlay appears with
/// numbers flashing in sequence — memorize the pattern, then enter it using keyboard 1-9.
/// 3 rounds of 4 numbers each, getting faster each round. Miss = reset all progress.
/// Right-click to cancel. 5-second cooldown after each use or cancel.
/// Given on job assignment, not purchasable.
/// </summary>
public class KeypadCrackerWeapon : BaseCarryable
{
	// --- Configuration ---

	private const float CooldownDuration = 5f;
	private const float MaxDistance = 150f;
	private const float MinDot = 0.95f; // ~18 degree look cone
	private const string CrackingSoundPath = "sounds/keypad_cracker/keypad_cracking.sound";
	private const string CrackSuccessSoundPath = "sounds/keypad_cracker/keypad_crack_success.sound";
	private const string CrackDenySoundPath = "sounds/keypad_cracker/keypad_crack_deny.sound";
	private const string CloudModelPath = "titanovsky.radio_walkietalkie";

	// --- Memory Game Configuration ---

	private const int TotalRounds = 3;
	private const int SequenceLength = 4;
	private static readonly float[] ShowDurations = { 0.5f, 0.4f, 0.3f };
	private static readonly float[] ShowGaps = { 0.15f, 0.12f, 0.1f };
	private const float PreShowDelay = 0.5f;
	private const float PostShowDelay = 0.3f;
	private const float InputTimeout = 6f;
	private const float RoundSuccessDelay = 0.6f;
	private const float FailFlashDuration = 0.6f;
	private const float SuccessFlashDuration = 0.4f;
	private const float KeypadDisplaySize = 380f;
	private const float HudFadeInDuration = 0.15f;

	// --- HUD Colors (matching _variables.scss design tokens) ---

	private static readonly Color HudBlue = new( 0.36f, 0.72f, 0.95f );      // $color-blue-light brighter variant
	private static readonly Color HudGreen = new( 0.25f, 0.69f, 0.25f );     // $color-green #40b040
	private static readonly Color HudRed = new( 0.88f, 0.25f, 0.25f );       // $color-red #e04040
	private static readonly Color HudGold = new( 0.88f, 0.63f, 0.19f );      // $color-gold #e0a030
	private static readonly Color HudWhite = Color.White;                      // $color-white #fff
	private static readonly Color HudText = new( 0.8f, 0.8f, 0.8f );         // $color-text #ccc
	private static readonly Color HudTextMuted = new( 0.6f, 0.6f, 0.6f );    // $color-text-muted #999

	// Key center positions as fraction of overlay image (3x3 grid, keys 1-9)
	private static readonly Vector2[] KeyPositions = new Vector2[]
	{
		new( 0.28f, 0.28f ), // key 1 (top-left)
		new( 0.505f, 0.28f ), // key 2 (top-center)
		new( 0.73f, 0.28f ), // key 3 (top-right)
		new( 0.28f, 0.51f ), // key 4 (mid-left)
		new( 0.505f, 0.51f ), // key 5 (mid-center)
		new( 0.73f, 0.51f ), // key 6 (mid-right)
		new( 0.28f, 0.74f ), // key 7 (bot-left)
		new( 0.505f, 0.74f ), // key 8 (bot-center)
		new( 0.73f, 0.74f ), // key 9 (bot-right)
	};

	// --- Enums ---

	private enum CrackerPhase { Idle, PreShow, Showing, PostShow, Input, RoundSuccess, Failed }
	private enum KeyVisualState { Dim, ShowHighlight, InputCorrect, InputWrong, Idle, Hover }

	// --- State ---

	private bool isCracking;
	private KeypadComponent targetKeypad;
	private TimeUntil cooldownTimer = 0;
	private bool cloudModelLoaded;
	private Model loadedCloudModel;

	// Memory game state
	private CrackerPhase phase;
	private int currentRound;
	private int[] currentSequence;
	private int showIndex;
	private int inputIndex;
	private RealTimeSince phaseTimer;
	private int lastInputKey;
	private bool lastInputCorrect;
	private RealTimeSince inputFlashTimer;
	private RealTimeSince timeSinceCrackStart;
	private int hoveredKey; // 0 = none, 1-9 = key under mouse cursor
	private bool wasMouseDown; // Manual edge detection for mouse click
	private bool pendingRoundSuccess; // Delays RoundSuccess transition for final key flash
	private bool lastInputWasRepeat; // True when the key pressed was already green (duplicate in sequence)
	private Vector2 virtualCursorPos; // Virtual cursor tracked via Input.AnalogLook
	private bool virtualCursorInitialized;

	// Overlay texture
	private static Texture overlayTexture;

	public static bool IsCrackingActive { get; private set; }
	public static bool IsLocalCracking { get; private set; }

	public override bool ShouldAvoid => true;

	public override bool WantsHideHud => isCracking;

	public override IReadOnlyList<(string Action, string Label)> ControlHints
	{
		get
		{
			if ( isCracking )
				return new[] { ("attack2", "Cancel") };

			// Hide hints during cooldown — HoldProgressBar in OnControl shows cooldown progress instead.
			if ( cooldownTimer > 0 )
				return Array.Empty<(string, string)>();

			return new[] { ("attack1", "Crack Keypad") };
		}
	}

	// --- Overlay Texture ---

	private static Texture GetOverlayTexture()
	{
		overlayTexture ??= Texture.LoadFromFileSystem( "textures/ui/keypad-cracker-overlay.png", FileSystem.Mounted );
		return overlayTexture;
	}

	// --- Lifecycle ---

	protected override void OnEnabled()
	{
		base.OnEnabled();

		if ( loadedCloudModel != null )
		{
			ApplyModelToWorldModel( loadedCloudModel );
		}
		else if ( !cloudModelLoaded )
		{
			_ = LoadCloudModel();
		}
	}

	public override void OnEquipped( Player player )
	{
		base.OnEquipped( player );
		HoldType = Sandbox.Citizen.CitizenAnimationHelper.HoldTypes.HoldItem;
	}

	protected override void OnUpdate()
	{
		base.OnUpdate();

		// Set right-hand-only hold
		var player = Owner;
		var controller = player?.Controller;
		if ( controller?.Renderer != null )
		{
			controller.Renderer.Set( "holdtype_handedness", (int)Sandbox.Citizen.CitizenAnimationHelper.Hand.Right );
		}
	}

	public override void OnHolstered( Player player )
	{
		base.OnHolstered( player );
		CancelCracking();
	}

	protected override void OnDisabled()
	{
		CancelCracking();
		base.OnDisabled();
	}

	// --- Main Control ---

	public override void OnControl( Player player )
	{
		base.OnControl( player );

		// Show cooldown progress bar (Razor HoldProgressBar, same style as surrender)
		if ( !isCracking && cooldownTimer > 0 )
		{
			float fraction = (float)cooldownTimer / CooldownDuration;
			Sandbox.UI.HoldProgressBar.Show( "keypad_cracker", "Cooldown...", fraction, "rgba( 150, 150, 150, 0.4 )" );
		}
		else
		{
			Sandbox.UI.HoldProgressBar.Hide( "keypad_cracker" );
		}

		// Loop cracking sound while active
		if ( isCracking && targetKeypad.IsValid() )
		{
			var keypadId = targetKeypad.GameObject.Id;
			if ( activeCrackingSounds.TryGetValue( keypadId, out var handle ) )
			{
				if ( !handle.IsValid() || handle.IsStopped )
				{
					activeCrackingSounds.Remove( keypadId );
					var newHandle = Sound.Play( CrackingSoundPath, targetKeypad.WorldPosition );
					if ( newHandle.IsValid() )
						activeCrackingSounds[keypadId] = newHandle;
				}
			}
		}

		if ( !isCracking )
		{
			// Start cracking with single left-click
			if ( Input.Pressed( "attack1" ) && cooldownTimer <= 0 )
			{
				UpdateCracking( player );
			}
			return;
		}

		// Update virtual cursor from mouse delta (read AnalogLook before zeroing)
		UpdateVirtualCursor();

		// Cancel with right-click
		if ( Input.Pressed( "attack2" ) )
		{
			CancelCracking();
		}

		// Phase updates
		if ( !isCracking ) return;

		switch ( phase )
		{
			case CrackerPhase.PreShow:
				if ( phaseTimer >= PreShowDelay )
				{
					phase = CrackerPhase.Showing;
					showIndex = 0;
					phaseTimer = 0;
				}
				break;

			case CrackerPhase.Showing:
			{
				float showCycleDuration = GetShowDuration() + GetShowGap();
				int newShowIndex = (int)( (float)phaseTimer / showCycleDuration );
				if ( newShowIndex >= currentSequence.Length )
				{
					phase = CrackerPhase.PostShow;
					phaseTimer = 0;
				}
				else
				{
					showIndex = newShowIndex;
				}
				break;
			}

			case CrackerPhase.PostShow:
				if ( phaseTimer >= PostShowDelay )
				{
					phase = CrackerPhase.Input;
					inputIndex = 0;
					phaseTimer = 0;
					lastInputKey = 0;
				}
				break;

			case CrackerPhase.Input:
				HandleNumberInput();
				// Transition to RoundSuccess after the final key flash plays
				if ( pendingRoundSuccess && inputFlashTimer >= SuccessFlashDuration )
				{
					pendingRoundSuccess = false;
					phase = CrackerPhase.RoundSuccess;
					phaseTimer = 0;
				}
				else if ( !pendingRoundSuccess && phaseTimer >= InputTimeout )
				{
					OnMemoryFail();
				}
				break;

			case CrackerPhase.RoundSuccess:
				if ( phaseTimer >= RoundSuccessDelay )
				{
					currentRound++;
					if ( currentRound >= TotalRounds )
					{
						RequestCompleteCrack( targetKeypad.GameObject.Id );
						ResetState();
						cooldownTimer = CooldownDuration;
					}
					else
					{
						StartNewRound();
					}
				}
				break;

			case CrackerPhase.Failed:
				if ( phaseTimer >= FailFlashDuration )
				{
					CancelCracking();
				}
				break;
		}

		// Freeze camera AFTER all input checks (zeroing AnalogLook before Input.Pressed
		// can clear pressed state in the same frame on some s&box builds)
		Input.AnalogLook = Angles.Zero;
	}

	private void UpdateCracking( Player player )
	{
		// Already cracking — no need to re-detect keypad
		if ( isCracking ) return;

		var keypad = FindLookedAtKeypad( player );
		if ( keypad == null ) return;

		// Validate the keypad is crackable
		var localSteamId = (long)( Connection.Local?.SteamId ?? default );

		if ( keypad.IsCracked ) return;
		if ( keypad.CrackingBySteamId != 0 && keypad.CrackingBySteamId != localSteamId ) return;

		// Start cracking
		{
			isCracking = true;
			IsCrackingActive = true;
			IsLocalCracking = true;
			currentRound = 0;
			targetKeypad = keypad;
			lastInputKey = 0;
			timeSinceCrackStart = 0;
			RequestStartCracking( keypad.GameObject.Id );
			StartNewRound();
		}
	}

	// --- Virtual Cursor ---

	private void UpdateVirtualCursor()
	{
		if ( !virtualCursorInitialized )
		{
			virtualCursorPos = Screen.Size / 2f;
			virtualCursorInitialized = true;
		}

		var look = Input.AnalogLook;
		float sensitivity = 20f;
		virtualCursorPos.x -= look.yaw * sensitivity;
		virtualCursorPos.y += look.pitch * sensitivity;

		// Clamp to screen
		virtualCursorPos.x = Math.Clamp( virtualCursorPos.x, 0, Screen.Size.x );
		virtualCursorPos.y = Math.Clamp( virtualCursorPos.y, 0, Screen.Size.y );
	}

	// --- Memory Game Logic ---

	private float GetShowDuration() => ShowDurations[Math.Clamp( currentRound, 0, ShowDurations.Length - 1 )];
	private float GetShowGap() => ShowGaps[Math.Clamp( currentRound, 0, ShowGaps.Length - 1 )];

	private void StartNewRound()
	{
		GenerateSequence( SequenceLength );
		phase = CrackerPhase.PreShow;
		phaseTimer = 0;
		showIndex = 0;
		inputIndex = 0;
		lastInputKey = 0;
		wasMouseDown = false;
		pendingRoundSuccess = false;
	}

	private void GenerateSequence( int length )
	{
		currentSequence = new int[length];
		for ( int i = 0; i < length; i++ )
		{
			currentSequence[i] = Random.Shared.Int( 1, 9 );
		}
	}

	private void HandleNumberInput()
	{
		// Update mouse hover state
		hoveredKey = GetKeyUnderMouse();

		// Check keyboard input (1-9 keys)
		int pressedKey = 0;
		for ( int i = 1; i <= 9; i++ )
		{
			if ( Input.Pressed( $"slot{i}" ) )
			{
				pressedKey = i;
				break;
			}
		}

		// Check mouse click on a key
		bool mouseClicked = Input.Pressed( "attack1" );
		if ( !mouseClicked )
		{
			// Fallback: manual edge detection via Input.Down
			bool isMouseDown = Input.Down( "attack1" );
			mouseClicked = isMouseDown && !wasMouseDown;
			wasMouseDown = isMouseDown;
		}
		else
		{
			wasMouseDown = true;
		}

		if ( pressedKey == 0 && hoveredKey > 0 && mouseClicked )
		{
			pressedKey = hoveredKey;
		}

		if ( pressedKey == 0 ) return;

		lastInputKey = pressedKey;
		inputFlashTimer = 0;

		// Check if this key was already green (appeared earlier in completed sequence)
		lastInputWasRepeat = false;
		for ( int i = 0; i < inputIndex; i++ )
		{
			if ( currentSequence[i] == pressedKey )
			{
				lastInputWasRepeat = true;
				break;
			}
		}

		if ( currentSequence[inputIndex] == pressedKey )
		{
			lastInputCorrect = true;
			inputIndex++;

			if ( inputIndex >= currentSequence.Length )
			{
				// Delay transition so the final key flash is visible
				pendingRoundSuccess = true;
			}
		}
		else
		{
			lastInputCorrect = false;
			OnMemoryFail();
		}
	}

	private int GetKeyUnderMouse()
	{
		var screenSize = Screen.Size;
		var scale = screenSize.y / 1080f;
		var center = new Vector2( screenSize.x / 2f, screenSize.y / 2f - 30f * scale );
		float keypadSize = KeypadDisplaySize * scale;
		float keypadLeft = center.x - keypadSize / 2f;
		float keypadTop = center.y - keypadSize / 2f;
		float keySize = 42f * scale;

		for ( int keyNum = 1; keyNum <= 9; keyNum++ )
		{
			int idx = keyNum - 1;
			var keyCenter = new Vector2(
				keypadLeft + KeyPositions[idx].x * keypadSize,
				keypadTop + KeyPositions[idx].y * keypadSize
			);

			if ( virtualCursorPos.x >= keyCenter.x - keySize / 2f &&
				 virtualCursorPos.x <= keyCenter.x + keySize / 2f &&
				 virtualCursorPos.y >= keyCenter.y - keySize / 2f &&
				 virtualCursorPos.y <= keyCenter.y + keySize / 2f )
				return keyNum;
		}

		return 0;
	}

	private void OnMemoryFail()
	{
		pendingRoundSuccess = false;
		phase = CrackerPhase.Failed;
		phaseTimer = 0;

		if ( targetKeypad.IsValid() )
			BroadcastCrackDeny( targetKeypad.WorldPosition );
	}

	// --- Cancel / Reset ---

	private void CancelCracking()
	{
		if ( !isCracking ) return;

		if ( targetKeypad.IsValid() )
		{
			RequestCancelCracking( targetKeypad.GameObject.Id );
		}

		ResetState();
		cooldownTimer = CooldownDuration;
	}

	private void ResetState()
	{
		isCracking = false;
		IsCrackingActive = false;
		IsLocalCracking = false;
		currentRound = 0;
		phase = CrackerPhase.Idle;
		currentSequence = null;
		showIndex = 0;
		inputIndex = 0;
		lastInputKey = 0;
		hoveredKey = 0;
		pendingRoundSuccess = false;
		virtualCursorInitialized = false;
		targetKeypad = null;
	}

	// --- Keypad Detection ---

	private KeypadComponent FindLookedAtKeypad( Player player )
	{
		if ( !player.IsValid() ) return null;

		var eyes = player.EyeTransform;

		KeypadComponent best = null;
		float bestDot = MinDot;

		foreach ( var keypad in Scene.GetAllComponents<KeypadComponent>() )
		{
			if ( !keypad.IsValid() || !keypad.GameObject.IsValid() ) continue;

			var toKeypad = keypad.WorldPosition - eyes.Position;
			if ( toKeypad.Length > MaxDistance ) continue;

			var dot = Vector3.Dot( eyes.Forward, toKeypad.Normal );
			if ( dot > bestDot )
			{
				bestDot = dot;
				best = keypad;
			}
		}

		return best;
	}

	// --- HUD Drawing ---

	public override void DrawHud( HudPainter painter, Vector2 crosshair )
	{
		var screenSize = Screen.Size;
		var scale = screenSize.y / 1080f;

		if ( isCracking )
		{
			DrawMemoryGame( painter, screenSize, scale );
		}
		else if ( cooldownTimer > 0 )
		{
			// Cooldown shown via HoldProgressBar (Razor), not HudPainter
		}
	}

	private void DrawMemoryGame( HudPainter painter, Vector2 screenSize, float scale )
	{
		var center = new Vector2( screenSize.x / 2f, screenSize.y / 2f - 30f * scale );
		var fadeAlpha = Math.Min( (float)timeSinceCrackStart / HudFadeInDuration, 1f );

		// Dark overlay
		painter.SetBlendMode( BlendMode.Normal );
		painter.DrawRect( new Rect( 0, 0, screenSize.x, screenSize.y ), Color.Black.WithAlpha( 0.55f * fadeAlpha ) );

		// Title
		DrawCrackingTitle( painter, center, scale, fadeAlpha );

		// Keypad overlay image
		DrawKeypadOverlay( painter, center, scale, fadeAlpha );

		// Numbers on keys with highlights
		DrawKeys( painter, center, scale, fadeAlpha );

		// Round indicators
		DrawRoundIndicators( painter, center, scale, fadeAlpha );

		// Mouse cursor (visible during input phase)
		if ( phase == CrackerPhase.Input )
		{
			DrawMouseCursor( painter, scale, fadeAlpha );
		}
	}

	private void DrawCrackingTitle( HudPainter painter, Vector2 center, float scale, float fadeAlpha )
	{
		float keypadSize = KeypadDisplaySize * scale;
		var dots = new string( '.', (int)( RealTime.Now * 2f % 4f ) );

		var textScope = new TextRendering.Scope( $"Cracking{dots}", HudWhite.WithAlpha( 0.85f * fadeAlpha ), 22f * scale );
		textScope.FontName = "Poppins";
		textScope.FontWeight = 600;
		textScope.Shadow = new TextRendering.Shadow { Enabled = true, Color = Color.Black.WithAlpha( 0.6f * fadeAlpha ), Offset = 1, Size = 3 };

		var textRect = new Rect( center.x - 120f * scale, center.y - keypadSize / 2f - 40f * scale, 240f * scale, 30f * scale );
		painter.SetBlendMode( BlendMode.Normal );
		painter.DrawText( textScope, textRect, TextFlag.Center );
	}

	private void DrawKeypadOverlay( HudPainter painter, Vector2 center, float scale, float fadeAlpha )
	{
		var tex = GetOverlayTexture();
		if ( tex == null ) return;

		float size = KeypadDisplaySize * scale;
		var rect = new Rect( center.x - size / 2f, center.y - size / 2f, size, size );

		painter.SetBlendMode( BlendMode.Normal );
		painter.DrawTexture( tex, rect, new Color( 1f, 1f, 1f, fadeAlpha ) );
	}

	private void DrawKeys( HudPainter painter, Vector2 center, float scale, float fadeAlpha )
	{
		float keypadSize = KeypadDisplaySize * scale;
		float keypadLeft = center.x - keypadSize / 2f;
		float keypadTop = center.y - keypadSize / 2f;

		for ( int keyNum = 1; keyNum <= 9; keyNum++ )
		{
			int idx = keyNum - 1;
			var keyCenter = new Vector2(
				keypadLeft + KeyPositions[idx].x * keypadSize,
				keypadTop + KeyPositions[idx].y * keypadSize
			);

			var keyState = GetKeyState( keyNum );
			DrawSingleKey( painter, keyCenter, keyNum, keyState, scale, fadeAlpha );
		}
	}

	private KeyVisualState GetKeyState( int keyNum )
	{
		switch ( phase )
		{
			case CrackerPhase.Showing:
			{
				float showCycleDuration = GetShowDuration() + GetShowGap();
				float cyclePos = (float)phaseTimer - showIndex * showCycleDuration;

				if ( showIndex < currentSequence.Length
					&& currentSequence[showIndex] == keyNum
					&& cyclePos >= 0f && cyclePos < GetShowDuration() )
				{
					return KeyVisualState.ShowHighlight;
				}
				return KeyVisualState.Dim;
			}

			case CrackerPhase.Input:
			{
				bool isLastPressed = lastInputKey == keyNum;
				bool isFlashing = isLastPressed && inputFlashTimer < SuccessFlashDuration;

				// Flash pulse only for repeat keys (already green) or wrong input
				if ( isFlashing )
				{
					if ( !lastInputCorrect )
						return KeyVisualState.InputWrong;

					// Only blink if the key was already green (confirms re-click on same number)
					if ( lastInputWasRepeat )
					{
						bool isBrightHalf = inputFlashTimer < SuccessFlashDuration * 0.5f;
						return isBrightHalf ? KeyVisualState.InputCorrect : KeyVisualState.Idle;
					}
				}

				// Already-entered correct keys glow green
				for ( int i = 0; i < inputIndex; i++ )
				{
					if ( currentSequence[i] == keyNum )
						return KeyVisualState.InputCorrect;
				}

				// Mouse hover highlight
				if ( hoveredKey == keyNum )
					return KeyVisualState.Hover;

				return KeyVisualState.Idle;
			}

			case CrackerPhase.RoundSuccess:
			{
				// Flash all sequence keys green
				if ( currentSequence != null )
				{
					for ( int i = 0; i < currentSequence.Length; i++ )
					{
						if ( currentSequence[i] == keyNum )
							return KeyVisualState.InputCorrect;
					}
				}
				return KeyVisualState.Dim;
			}

			case CrackerPhase.Failed:
				return KeyVisualState.InputWrong;

			default:
				return KeyVisualState.Dim;
		}
	}

	private void DrawSingleKey( HudPainter painter, Vector2 keyCenter, int keyNum, KeyVisualState state, float scale, float fadeAlpha )
	{
		float fontSize = 28f * scale;

		Color textColor;

		switch ( state )
		{
			case KeyVisualState.ShowHighlight:
				textColor = HudBlue.WithAlpha( 1f * fadeAlpha );
				break;

			case KeyVisualState.InputCorrect:
				textColor = HudGreen.WithAlpha( 1f * fadeAlpha );
				break;

			case KeyVisualState.InputWrong:
				textColor = HudRed.WithAlpha( 1f * fadeAlpha );
				break;

			case KeyVisualState.Hover:
				textColor = HudWhite.WithAlpha( 1f * fadeAlpha );
				break;

			case KeyVisualState.Idle:
				textColor = HudWhite.WithAlpha( 0.9f * fadeAlpha );
				break;

			case KeyVisualState.Dim:
			default:
				textColor = HudWhite.WithAlpha( 0.7f * fadeAlpha );
				break;
		}

		painter.SetBlendMode( BlendMode.Normal );

		var textRect = new Rect( keyCenter.x - 20f * scale, keyCenter.y - 18f * scale, 40f * scale, 36f * scale );
		string numStr = keyNum.ToString();
		float outlineOffset = 1.5f * scale;

		// Black outline pass — draw text offset in 4 directions
		var outlineColor = Color.Black.WithAlpha( 0.9f * fadeAlpha );
		var outlineScope = new TextRendering.Scope( numStr, outlineColor, fontSize );
		outlineScope.FontName = "Poppins";
		outlineScope.FontWeight = 700;

		painter.DrawText( outlineScope, textRect.Shrink( -outlineOffset, 0, outlineOffset, 0 ), TextFlag.Center );
		painter.DrawText( outlineScope, textRect.Shrink( outlineOffset, 0, -outlineOffset, 0 ), TextFlag.Center );
		painter.DrawText( outlineScope, textRect.Shrink( 0, -outlineOffset, 0, outlineOffset ), TextFlag.Center );
		painter.DrawText( outlineScope, textRect.Shrink( 0, outlineOffset, 0, -outlineOffset ), TextFlag.Center );

		// Main text on top
		var textScope = new TextRendering.Scope( numStr, textColor, fontSize );
		textScope.FontName = "Poppins";
		textScope.FontWeight = 700;

		painter.DrawText( textScope, textRect, TextFlag.Center );
	}

	private void DrawInstructions( HudPainter painter, Vector2 center, float scale, float fadeAlpha )
	{
		float keypadSize = KeypadDisplaySize * scale;

		string text = phase switch
		{
			CrackerPhase.PreShow => "Watch the sequence...",
			CrackerPhase.Showing => "Watch the sequence...",
			CrackerPhase.PostShow => "Get ready...",
			CrackerPhase.Input => "Enter the sequence (1-9)",
			CrackerPhase.RoundSuccess => "Correct!",
			CrackerPhase.Failed => "Wrong! Cracker reset.",
			_ => ""
		};

		Color textColor = phase switch
		{
			CrackerPhase.RoundSuccess => new Color( 0.2f, 0.95f, 0.5f, 0.9f * fadeAlpha ),
			CrackerPhase.Failed => new Color( 0.95f, 0.25f, 0.25f, 0.9f * fadeAlpha ),
			_ => new Color( 1f, 1f, 1f, 0.6f * fadeAlpha )
		};

		if ( string.IsNullOrEmpty( text ) ) return;

		var textScope = new TextRendering.Scope( text, textColor, 14f * scale );
		textScope.FontName = "Poppins";
		textScope.FontWeight = 600;
		textScope.Shadow = new TextRendering.Shadow { Enabled = true, Color = new Color( 0, 0, 0, 0.6f * fadeAlpha ), Offset = 1, Size = 2 };

		var textRect = new Rect( center.x - 150f * scale, center.y + keypadSize / 2f + 15f * scale, 300f * scale, 24f * scale );
		painter.SetBlendMode( BlendMode.Normal );
		painter.DrawText( textScope, textRect, TextFlag.Center );
	}

	private void DrawRoundIndicators( HudPainter painter, Vector2 center, float scale, float fadeAlpha )
	{
		float keypadSize = KeypadDisplaySize * scale;
		float dotRadius = 7f * scale;
		float spacing = 24f * scale;
		float yPos = center.y + keypadSize / 2f + 24f * scale;

		for ( int i = 0; i < TotalRounds; i++ )
		{
			float x = center.x + ( i - 1 ) * spacing;
			var pos = new Vector2( x, yPos );

			if ( i < currentRound )
			{
				// Completed — green filled
				painter.DrawCircle( pos, dotRadius, HudGreen.WithAlpha( 0.9f * fadeAlpha ) );
				painter.DrawCircle( pos, dotRadius * 0.5f, HudGreen.WithAlpha( 0.4f * fadeAlpha ) );
			}
			else if ( i == currentRound && phase != CrackerPhase.Idle )
			{
				// Current round — gold
				painter.DrawCircle( pos, dotRadius, HudGold.WithAlpha( 0.8f * fadeAlpha ) );
			}
			else
			{
				// Pending — frosted glass
				painter.DrawCircle( pos, dotRadius, HudWhite.WithAlpha( 0.15f * fadeAlpha ) );
				painter.DrawCircle( pos, dotRadius - 2f * scale, Color.Black.WithAlpha( 0.3f * fadeAlpha ) );
			}
		}
	}

	private void DrawMouseCursor( HudPainter painter, float scale, float fadeAlpha )
	{
		var pos = virtualCursorPos;
		float size = 6f * scale;
		float outerSize = 12f * scale;

		// Outer ring
		painter.SetBlendMode( BlendMode.Normal );
		painter.DrawCircle( pos, outerSize, HudWhite.WithAlpha( 0.3f * fadeAlpha ) );

		// Inner dot
		painter.DrawCircle( pos, size, HudWhite.WithAlpha( 0.9f * fadeAlpha ) );
	}

	// --- RPCs ---

	[Rpc.Host]
	public static void RequestStartCracking( Guid keypadGoId )
	{
		if ( !Networking.IsHost ) return;

		var callerSteamId = (long)Rpc.Caller.SteamId;

		// Validate caller is thief
		var callerJobId = JobManager.Current?.GetPlayerJobId( callerSteamId ) ?? "";
		if ( callerJobId != "thief" ) return;

		var go = Game.ActiveScene.Directory.FindByGuid( keypadGoId );
		var keypad = go?.GetComponent<KeypadComponent>();
		if ( keypad == null ) return;

		if ( keypad.IsCracked ) return;
		if ( keypad.CrackingBySteamId != 0 && keypad.CrackingBySteamId != callerSteamId ) return;

		keypad.StartCracking( callerSteamId );

		// Start cracking sound for all clients
		BroadcastCrackingSound( keypadGoId, keypad.WorldPosition, true );
	}

	[Rpc.Host]
	public static void RequestCancelCracking( Guid keypadGoId )
	{
		if ( !Networking.IsHost ) return;

		var callerSteamId = (long)Rpc.Caller.SteamId;

		var go = Game.ActiveScene.Directory.FindByGuid( keypadGoId );
		var keypad = go?.GetComponent<KeypadComponent>();
		if ( keypad == null ) return;

		keypad.CancelCracking( callerSteamId );

		// Stop cracking sound for all clients
		BroadcastCrackingSound( keypadGoId, keypad.WorldPosition, false );
	}

	[Rpc.Host]
	public static void RequestCompleteCrack( Guid keypadGoId )
	{
		if ( !Networking.IsHost ) return;

		var callerSteamId = (long)Rpc.Caller.SteamId;

		// Validate caller is thief
		var callerJobId = JobManager.Current?.GetPlayerJobId( callerSteamId ) ?? "";
		if ( callerJobId != "thief" ) return;

		var go = Game.ActiveScene.Directory.FindByGuid( keypadGoId );
		var keypad = go?.GetComponent<KeypadComponent>();
		if ( keypad == null ) return;

		if ( keypad.IsCracked ) return;
		if ( keypad.CrackingBySteamId != callerSteamId ) return;

		keypad.CompleteCrack();

		// Stop cracking sound and play success sound for all clients
		BroadcastCrackingSound( keypadGoId, keypad.WorldPosition, false );
		BroadcastCrackSuccess( keypad.WorldPosition );
	}

	// --- Sound Broadcasting ---

	private static readonly Dictionary<Guid, SoundHandle> activeCrackingSounds = new();

	[Rpc.Broadcast]
	public static void BroadcastCrackingSound( Guid keypadGoId, Vector3 position, bool start )
	{
		if ( Application.IsDedicatedServer ) return;

		// Stop any existing sound for this keypad
		if ( activeCrackingSounds.TryGetValue( keypadGoId, out var existingHandle ) )
		{
			if ( existingHandle.IsValid() )
				existingHandle.Stop();
			activeCrackingSounds.Remove( keypadGoId );
		}

		if ( start )
		{
			var handle = Sound.Play( CrackingSoundPath, position );
			if ( handle.IsValid() )
				activeCrackingSounds[keypadGoId] = handle;
		}
	}

	[Rpc.Broadcast]
	public static void BroadcastCrackSuccess( Vector3 position )
	{
		if ( Application.IsDedicatedServer ) return;
		Sound.Play( CrackSuccessSoundPath, position );
	}

	[Rpc.Broadcast]
	public static void BroadcastCrackDeny( Vector3 position )
	{
		if ( Application.IsDedicatedServer ) return;
		Sound.Play( CrackDenySoundPath, position );
	}

	// --- Cloud Model Loading ---

	private async Task LoadCloudModel()
	{
		Model model = null;

		if ( Package.TryGetCached( CloudModelPath, out _, false ) )
		{
			model = await Cloud.Load<Model>( CloudModelPath );
		}
		else
		{
			var package = await Package.FetchAsync( CloudModelPath, false );
			if ( package is not null && package.TypeName == "model" )
			{
				model = await Cloud.Load<Model>( CloudModelPath );
			}
			else
			{
				Log.Warning( $"Keypad cracker model '{CloudModelPath}' not found or not a model (type={package?.TypeName})" );
				return;
			}
		}

		if ( model == null )
		{
			Log.Warning( $"Failed to load keypad cracker cloud model '{CloudModelPath}'" );
			return;
		}

		cloudModelLoaded = true;
		loadedCloudModel = model;

		ApplyModelToWorldModel( model );
	}

	private void ApplyModelToWorldModel( Model model )
	{
		if ( !WorldModel.IsValid() ) return;
		var renderer = WorldModel.GetComponentInChildren<SkinnedModelRenderer>();
		if ( renderer.IsValid() )
		{
			renderer.Model = model;
			renderer.GameObject.LocalPosition = Vector3.Forward * 5f + Vector3.Left * -2f + Vector3.Backward * 4f + Vector3.Backward * 3f + Vector3.Up * 2f + Vector3.Left * 2f;
			renderer.GameObject.LocalRotation = Rotation.FromRoll( -90f ) * Rotation.FromYaw( 20f ) * Rotation.FromRoll( 90f ) * Rotation.FromYaw( 45f ) * Rotation.FromPitch( -15f ) * Rotation.FromYaw( 20f ) * Rotation.FromRoll( -10f );
			renderer.GameObject.LocalScale = Vector3.One * 3f;
			renderer.Tint = new Color( 0.5f, 0f, 0f );
		}
	}

	public override void OnFrameUpdate( Player player )
	{
		base.OnFrameUpdate( player );

		if ( cloudModelLoaded && ViewModel.IsValid() )
		{
			ApplyCloudModelToViewModel();
			HideLeftArm();
		}
	}

	private void HideLeftArm()
	{
		if ( !ViewModel.IsValid() ) return;

		var vmRenderer = ViewModel.GetComponentInChildren<SkinnedModelRenderer>();
		if ( vmRenderer == null ) return;

		var leftArmBone = vmRenderer.GetBoneObject( "arm_upper_L" );
		if ( leftArmBone != null )
		{
			leftArmBone.Flags = leftArmBone.Flags.WithFlag( GameObjectFlags.ProceduralBone, true );
			leftArmBone.LocalScale = Vector3.Zero;
		}
	}

	private GameObject currentVmModel;

	private async void ApplyCloudModelToViewModel()
	{
		if ( currentVmModel.IsValid() ) return;

		var model = loadedCloudModel;
		if ( model == null )
		{
			if ( Package.TryGetCached( CloudModelPath, out _, false ) )
			{
				model = await Cloud.Load<Model>( CloudModelPath );
			}
		}

		if ( model == null ) return;
		if ( !ViewModel.IsValid() ) return;

		var vmRenderer = ViewModel.GetComponentInChildren<SkinnedModelRenderer>();
		if ( vmRenderer == null ) return;

		var holdBone = vmRenderer.GetBoneObject( "hold_R" );
		if ( holdBone == null ) holdBone = vmRenderer.GameObject;

		var modelGo = new GameObject( true, "cracker_held" );
		modelGo.Parent = holdBone;
		modelGo.LocalPosition = Vector3.Forward * -2f + Vector3.Up * 2.75f + Vector3.Backward * 2f;
		modelGo.LocalRotation = Rotation.FromRoll( -90f ) * Rotation.FromYaw( 20f ) * Rotation.FromRoll( 90f ) * Rotation.FromPitch( -90f );
		modelGo.LocalScale = Vector3.One * 2f;
		modelGo.Flags |= GameObjectFlags.NotSaved | GameObjectFlags.NotNetworked;

		var modelRenderer = modelGo.AddComponent<ModelRenderer>();
		modelRenderer.Model = model;
		modelRenderer.RenderType = ModelRenderer.ShadowRenderType.Off;
		modelRenderer.RenderOptions.Game = false;
		modelRenderer.RenderOptions.Overlay = true;
		modelRenderer.RenderOptions.Bloom = false;
		modelRenderer.RenderOptions.AfterUI = false;
		modelRenderer.Tint = new Color( 0.5f, 0f, 0f );

		currentVmModel = modelGo;
	}
}
