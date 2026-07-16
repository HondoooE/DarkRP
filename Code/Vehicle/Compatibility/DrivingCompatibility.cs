using Sandbox.Database.Dto;

namespace Sandbox.Driving
{
	public enum MaterialTypes
	{
		Default,
		Metallic,
		Matte,
		Chrome
	}

	public sealed class InputResolver
	{
		public float Throttle => Input.Down( "Forward" ) ? 1f : 0f;
		public float Brake => Input.Down( "Backward" ) ? 1f : 0f;
		public float Steer => (Input.Down( "Right" ) ? 1f : 0f) - (Input.Down( "Left" ) ? 1f : 0f);

		public bool Down( string action ) => Input.Down( action );
		public bool Pressed( string action ) => Input.Pressed( action );
		public bool Released( string action ) => Input.Released( action );

		public void TriggerHaptics( float leftMotor, float rightMotor, float leftTrigger = 0f, float rightTrigger = 0f, int duration = 500 ) { }
		public void TriggerHaptics( VeloX.HapticEffect effect, float lengthScale = 1, float frequencyScale = 1, float amplitudeScale = 1 ) { }
		public void StopAllHaptics() { }
	}

	public sealed class RadioEntry
	{
		public string url { get; set; }
	}

	public interface IRadioListener
	{
		void OnChange( RadioEntry radio );
		void OnVolumeChange( float volume );
	}

	public static class RadioSettings
	{
		public static bool ListenToOthersRadio { get; set; }
	}

	public static class VolumeSettings
	{
		public static float RadioVolume { get; set; } = 0.4f;
	}

	public static class Settings
	{
		public static void Save() { }
	}

	public sealed class Sticker
	{
		public int Layer { get; set; }

		public static Sticker FromDto( StickerDto dto ) => dto is null ? null : new Sticker { Layer = dto.Layer };
		public StickerDto ToDto() => new() { Layer = Layer };
	}

	public static class StickerBaker
	{
		public static void MarkDirty( Vehicle vehicle ) { }
		public static Task BakeAndApply( Vehicle vehicle, IReadOnlyList<Sticker> stickers ) => Task.CompletedTask;
		public static void Cleanup( Vehicle vehicle ) { }
	}

	public static class GraphicsSettings
	{
		public static bool EnableTireSmoke { get; set; } = true;
	}
}
