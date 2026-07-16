namespace Sandbox;

public sealed class WireInput
{
	public WireInput( GameObject entity, string name, string type, object defaultValue = null )
	{
		Entity = entity;
		Name = name;
		Type = type;
		Value = defaultValue ?? IWireComponent.GetDefaultValueFromType( type );
	}

	public GameObject Entity { get; }
	public string Name { get; }
	public string Type { get; }
	public object Value { get; set; }
	public WireOutput ConnectedOutput { get; set; }

	public float AsFloat => Convert.ToSingle( Value ?? 0.0f );
	public bool AsBool => Convert.ToBoolean( Value ?? false );
	public int AsInt => Convert.ToInt32( Value ?? 0 );

	public Vector3 AsVector3 => Value switch
	{
		Vector3 vector => vector,
		float value => new Vector3( value, value, value ),
		int value => new Vector3( value, value, value ),
		Angles angles => angles.Forward,
		Rotation rotation => rotation.Forward,
		_ => Vector3.Zero
	};
}

public interface IWireInputComponent : IWireComponent
{
	void WireInitialize();

	void WireTriggerInput<T>( string inputName, T value )
	{
		EnsureInputsInitialized();

		if ( !WirePorts.Inputs.TryGetValue( inputName, out var input ) )
			return;

		input.Value = value;

		if ( WirePorts.InputHandlers.TryGetValue( inputName, out var handler ) )
			handler( value );
	}

	WireInput GetInput( string inputName )
	{
		EnsureInputsInitialized();
		return WirePorts.Inputs[inputName];
	}

	string[] GetInputNames( bool withValues = false )
	{
		EnsureInputsInitialized();

		return !withValues
			? WirePorts.Inputs.Keys.ToArray()
			: WirePorts.Inputs.Values.Select( input => $"{input.Name} [{input.Type}]: {input.Value}" ).ToArray();
	}

	void DisconnectInput( string inputName )
	{
		EnsureInputsInitialized();

		if ( !WirePorts.Inputs.TryGetValue( inputName, out var input ) )
			return;

		DisconnectInput( input );
	}

	void DisconnectInput( WireInput input )
	{
		if ( input.ConnectedOutput is not null )
		{
			input.ConnectedOutput.ConnectedInputs.Remove( input );
			input.ConnectedOutput = null;
		}

		WireTriggerInput( input.Name, IWireComponent.GetDefaultValueFromType( input.Type ) );
	}

	void EnsureInputsInitialized()
	{
		if ( WirePorts.InputsInitialized )
			return;

		WirePorts.InputsInitialized = true;
		WireInitialize();
	}
}

public abstract class BaseWireInputComponent : BaseWireComponent, IWireInputComponent
{
	public abstract void WireInitialize();
}
