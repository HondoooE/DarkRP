using System.Text.Json;
using System.Text.Json.Serialization;

namespace VeloX
{
	public static class GraphicsSettings
	{
		public static bool EnableTireSmoke { get; set; } = true;
	}

	public enum HapticEffect
	{
		SoftImpact,
		HardImpact
	}

	[AssetType( Name = "Engine Stream", Extension = "engstr", Category = "VeloX" )]
	public sealed class EngineStream : GameResource
	{
		public StreamParameters Parameters { get; set; }
		public Dictionary<string, Layer> Layers { get; set; } = [];

		public sealed class StreamParameters
		{
			public float WobbleFrequency { get; set; } = 1f;
			public float WobbleStrength { get; set; }
			public float Pitch { get; set; } = 1f;
			public float RedlineStrength { get; set; }
			public float RedlineFrequency { get; set; } = 1f;
			public float Volume { get; set; } = 1f;
		}

		public sealed class Layer
		{
			public string AudioPath { get; set; }
			public bool UseRedline { get; set; }
			public List<VeloX.Audio.Controller> Controllers { get; set; } = [];
		}

		public readonly record struct FloatRange( float Min, float Max )
		{
			public float Remap( float value, float outputMin, float outputMax )
			{
				if ( Math.Abs( Max - Min ) < 0.0001f )
					return outputMin;

				var fraction = Math.Clamp( (value - Min) / (Max - Min), 0f, 1f );
				return outputMin + (outputMax - outputMin) * fraction;
			}
		}
	}
}

namespace VeloX.Audio
{
	[JsonConverter( typeof( ControllerJsonConverter ) )]
	public sealed class Controller
	{
		public enum InputTypes
		{
			Throttle,
			RpmFraction
		}

		public enum OutputTypes
		{
			Volume,
			Pitch
		}

		public InputTypes InputParameter { get; set; }
		public OutputTypes OutputParameter { get; set; }
		public VeloX.EngineStream.FloatRange InputRange { get; set; } = new( 0f, 1f );
		public VeloX.EngineStream.FloatRange OutputRange { get; set; } = new( 0f, 1f );
	}

	public sealed class ControllerJsonConverter : JsonConverter<Controller>
	{
		public override Controller Read( ref Utf8JsonReader reader, Type typeToConvert, JsonSerializerOptions options )
		{
			return reader.TokenType switch
			{
				JsonTokenType.StartArray => ReadArray( ref reader ),
				JsonTokenType.StartObject => ReadObject( ref reader ),
				_ => throw new JsonException( $"Unexpected controller token {reader.TokenType}" )
			};
		}

		public override void Write( Utf8JsonWriter writer, Controller value, JsonSerializerOptions options )
		{
			writer.WriteStartArray();
			writer.WriteStringValue( value.InputParameter.ToString() );
			writer.WriteNumberValue( value.InputRange.Min );
			writer.WriteNumberValue( value.InputRange.Max );
			writer.WriteStringValue( value.OutputParameter.ToString() );
			writer.WriteNumberValue( value.OutputRange.Min );
			writer.WriteNumberValue( value.OutputRange.Max );
			writer.WriteEndArray();
		}

		private static Controller ReadArray( ref Utf8JsonReader reader )
		{
			reader.Read();
			var input = ReadEnum<Controller.InputTypes>( ref reader );
			reader.Read();
			var inputMin = reader.GetSingle();
			reader.Read();
			var inputMax = reader.GetSingle();
			reader.Read();
			var output = ReadEnum<Controller.OutputTypes>( ref reader );
			reader.Read();
			var outputMin = reader.GetSingle();
			reader.Read();
			var outputMax = reader.GetSingle();

			while ( reader.TokenType != JsonTokenType.EndArray )
				reader.Read();

			return new Controller
			{
				InputParameter = input,
				InputRange = new VeloX.EngineStream.FloatRange( inputMin, inputMax ),
				OutputParameter = output,
				OutputRange = new VeloX.EngineStream.FloatRange( outputMin, outputMax )
			};
		}

		private static Controller ReadObject( ref Utf8JsonReader reader )
		{
			var controller = new Controller();

			while ( reader.Read() && reader.TokenType != JsonTokenType.EndObject )
			{
				if ( reader.TokenType != JsonTokenType.PropertyName )
					continue;

				var property = reader.GetString();
				reader.Read();

				switch ( property )
				{
					case nameof( Controller.InputParameter ):
						controller.InputParameter = ReadEnum<Controller.InputTypes>( ref reader );
						break;
					case nameof( Controller.OutputParameter ):
						controller.OutputParameter = ReadEnum<Controller.OutputTypes>( ref reader );
						break;
					case nameof( Controller.InputRange ):
						controller.InputRange = JsonSerializer.Deserialize<VeloX.EngineStream.FloatRange>( ref reader, options: null );
						break;
					case nameof( Controller.OutputRange ):
						controller.OutputRange = JsonSerializer.Deserialize<VeloX.EngineStream.FloatRange>( ref reader, options: null );
						break;
					default:
						reader.Skip();
						break;
				}
			}

			return controller;
		}

		private static T ReadEnum<T>( ref Utf8JsonReader reader ) where T : struct, Enum
		{
			if ( reader.TokenType == JsonTokenType.String
				&& Enum.TryParse<T>( reader.GetString(), ignoreCase: true, out var value ) )
				return value;

			if ( reader.TokenType == JsonTokenType.Number )
				return (T)Enum.ToObject( typeof( T ), reader.GetInt32() );

			throw new JsonException( $"Unable to read {typeof( T ).Name}" );
		}
	}
}

namespace VeloX.Utils
{
	public static class VeloXUnitExtensions
	{
		public static float RPMToAngularVelocity( this float rpm ) => rpm * MathF.PI * 2f / 60f;

		public static float SignedAngle( this Vector3 from, Vector3 to, Vector3 axis )
		{
			var cross = from.Cross( to );
			var angle = MathF.Atan2( cross.Dot( axis ), from.Dot( to ) );
			return angle * 180f / MathF.PI;
		}
	}
}
