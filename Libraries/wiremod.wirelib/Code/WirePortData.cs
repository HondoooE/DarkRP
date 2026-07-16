namespace Sandbox;

public sealed class WirePortData
{
	public bool InputsInitialized { get; set; }
	public Dictionary<string, Action<object>> InputHandlers { get; } = [];
	public Dictionary<string, WireInput> Inputs { get; } = [];
	public Dictionary<string, WireOutput> Outputs { get; } = [];
}

public interface IWireComponent
{
	WirePortData WirePorts { get; }

	string GetOverlayText()
	{
		return "";
	}

	public static object GetDefaultValueFromType( string type )
	{
		return type.ToLowerInvariant() switch
		{
			"bool" => false,
			"int" => 0,
			"float" => 0.0f,
			"string" => "",
			"vector3" => Vector3.Zero,
			"angle" => Angles.Zero,
			"rotation" => Rotation.Identity,
			"gameobject" => null,
			"any" => null,
			_ => null
		};
	}
}

public abstract class BaseWireComponent : Component, IWireComponent
{
	public WirePortData WirePorts { get; } = new();

	[Rpc.Broadcast( NetFlags.Reliable )]
	public void WireConnect( GameObject inputObject, string outputName, string inputName )
	{
		if ( this is not IWireOutputComponent output )
			return;

		var input = inputObject?.GetComponent<IWireInputComponent>();
		if ( input is null )
			return;

		output.ConnectInput( input, outputName, inputName );
	}

	[Rpc.Broadcast( NetFlags.Reliable )]
	public void DisconnectInput( string inputName )
	{
		if ( this is IWireInputComponent input )
			input.DisconnectInput( inputName );
	}
}
