namespace Sandbox;

public static class WireInputRegistration
{
	public static void RegisterInputHandler( this IWireInputComponent component, string inputName, Action<float> handler, float defaultValue = 0.0f )
	{
		component.WirePorts.InputHandlers[inputName] = value => handler( ToFloat( value ) );
		component.WirePorts.Inputs[inputName] = new WireInput( ((Component)component).GameObject, inputName, "float", defaultValue );
	}

	public static void RegisterInputHandler( this IWireInputComponent component, string inputName, Action<bool> handler, bool defaultValue = false )
	{
		component.WirePorts.InputHandlers[inputName] = value => handler( ToBool( value ) );
		component.WirePorts.Inputs[inputName] = new WireInput( ((Component)component).GameObject, inputName, "bool", defaultValue );
	}

	public static void RegisterInputHandler( this IWireInputComponent component, string inputName, Action<int> handler, int defaultValue = 0 )
	{
		component.WirePorts.InputHandlers[inputName] = value => handler( Convert.ToInt32( ToFloat( value ) ) );
		component.WirePorts.Inputs[inputName] = new WireInput( ((Component)component).GameObject, inputName, "int", defaultValue );
	}

	public static void RegisterInputHandler( this IWireInputComponent component, string inputName, Action<string> handler, string defaultValue = "" )
	{
		component.WirePorts.InputHandlers[inputName] = value => handler( value?.ToString() ?? "" );
		component.WirePorts.Inputs[inputName] = new WireInput( ((Component)component).GameObject, inputName, "string", defaultValue );
	}

	public static void RegisterInputHandler( this IWireInputComponent component, string inputName, Action<Vector3> handler, Vector3 defaultValue = default )
	{
		component.WirePorts.InputHandlers[inputName] = value => handler( ToVector3( value ) );
		component.WirePorts.Inputs[inputName] = new WireInput( ((Component)component).GameObject, inputName, "vector3", defaultValue );
	}

	public static void RegisterAnyInputHandler( this IWireInputComponent component, string inputName, Action<object> handler )
	{
		component.WirePorts.InputHandlers[inputName] = handler;
		component.WirePorts.Inputs[inputName] = new WireInput( ((Component)component).GameObject, inputName, "any" );
	}

	static float ToFloat( object value )
	{
		return value switch
		{
			null => 0.0f,
			bool boolValue => boolValue ? 1.0f : 0.0f,
			Vector3 vector => vector.Length,
			_ => Convert.ToSingle( value )
		};
	}

	static bool ToBool( object value )
	{
		return value switch
		{
			null => false,
			bool boolValue => boolValue,
			Vector3 vector => !vector.IsNearZeroLength,
			_ => Math.Abs( Convert.ToSingle( value ) ) > 0.0001f
		};
	}

	static Vector3 ToVector3( object value )
	{
		return value switch
		{
			Vector3 vector => vector,
			float number => new Vector3( number, number, number ),
			int number => new Vector3( number, number, number ),
			Angles angles => angles.Forward,
			Rotation rotation => rotation.Forward,
			_ => Vector3.Zero
		};
	}
}
