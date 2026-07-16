namespace Sandbox;

public sealed class WireOutput
{
	public WireOutput( GameObject entity, string name, string type )
	{
		Entity = entity;
		Name = name;
		Type = type;
		Value = IWireComponent.GetDefaultValueFromType( type );
	}

	public GameObject Entity { get; }
	public string Name { get; }
	public string Type { get; }
	public object Value { get; set; }
	public List<WireInput> ConnectedInputs { get; } = [];
	public int TriggerCount { get; set; }
	public int TriggerTick { get; set; }
}

public readonly struct PortType
{
	public string Name { get; init; }
	public string Type { get; init; }

	public static PortType Any( string name ) => new() { Name = name, Type = "any" };
	public static PortType Bool( string name ) => new() { Name = name, Type = "bool" };
	public static PortType Int( string name ) => new() { Name = name, Type = "int" };
	public static PortType Float( string name ) => new() { Name = name, Type = "float" };
	public static PortType String( string name ) => new() { Name = name, Type = "string" };
	public static PortType Vector3( string name ) => new() { Name = name, Type = "vector3" };
	public static PortType Angle( string name ) => new() { Name = name, Type = "angle" };
	public static PortType Rotation( string name ) => new() { Name = name, Type = "rotation" };
	public static PortType GameObject( string name ) => new() { Name = name, Type = "gameobject" };
}

public interface IWireOutputComponent : IWireComponent
{
	PortType[] WireGetOutputs();

	void WireInitializeOutputs()
	{
	}

	void WireTriggerOutput<T>( string outputName, T value )
	{
		var output = GetOutput( outputName );
		if ( Equals( output.Value, value ) )
			return;

		var tick = (Time.Now * 50).FloorToInt();
		if ( output.TriggerTick != tick )
		{
			output.TriggerTick = tick;
			output.TriggerCount = 1;
		}
		else if ( output.TriggerCount >= 8 )
		{
			return;
		}
		else
		{
			output.TriggerCount++;
		}

		output.Value = value;

		foreach ( var input in output.ConnectedInputs.ToArray() )
		{
			if ( !input.Entity.IsValid() )
			{
				output.ConnectedInputs.Remove( input );
				continue;
			}

			if ( input.Entity.GetComponent<IWireInputComponent>() is { } receiver )
				receiver.WireTriggerInput( input.Name, value );
		}
	}

	void ConnectInput( IWireInputComponent inputComponent, string outputName, string inputName )
	{
		var output = GetOutput( outputName );
		var input = inputComponent.GetInput( inputName );

		if ( !TypesCanConnect( output.Type, input.Type ) )
			return;

		if ( input.ConnectedOutput is not null )
			inputComponent.DisconnectInput( input );

		input.ConnectedOutput = output;
		output.ConnectedInputs.Add( input );
		inputComponent.WireTriggerInput( input.Name, output.Value );
	}

	WireOutput GetOutput( string outputName )
	{
		EnsureOutputsInitialized();
		return WirePorts.Outputs[outputName];
	}

	string[] GetOutputNames( bool withValues = false )
	{
		EnsureOutputsInitialized();

		return !withValues
			? WirePorts.Outputs.Keys.ToArray()
			: WirePorts.Outputs.Values.Select( output => $"{output.Name} [{output.Type}]: {output.Value}" ).ToArray();
	}

	void EnsureOutputsInitialized()
	{
		if ( WirePorts.Outputs.Count > 0 )
			return;

		foreach ( var port in WireGetOutputs() )
			WirePorts.Outputs[port.Name] = new WireOutput( ((Component)this).GameObject, port.Name, port.Type );

		WireInitializeOutputs();
	}

	static bool TypesCanConnect( string outputType, string inputType )
	{
		return string.Equals( outputType, inputType, StringComparison.OrdinalIgnoreCase )
			|| string.Equals( outputType, "any", StringComparison.OrdinalIgnoreCase )
			|| string.Equals( inputType, "any", StringComparison.OrdinalIgnoreCase );
	}
}

public abstract class BaseWireOutputComponent : BaseWireComponent, IWireOutputComponent
{
	public abstract PortType[] WireGetOutputs();
	public virtual void WireInitializeOutputs() { }
}

public abstract class BaseWireInputOutputComponent : BaseWireComponent, IWireInputComponent, IWireOutputComponent
{
	public abstract void WireInitialize();
	public abstract PortType[] WireGetOutputs();
	public virtual void WireInitializeOutputs() { }
}
