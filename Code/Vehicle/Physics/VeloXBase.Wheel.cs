using Sandbox;
using System.Collections.Generic;
using System.Linq;

namespace VeloX;

public abstract partial class VeloXBase
{

	public float CombinedLoad { get; protected set; }
	[Property] public List<VeloXWheel> Wheels { get; set; }
	[Property] public TagSet WheelIgnoredTags { get; set; }
	public bool IsOnGround
	{
		get
		{
			if ( Wheels is null )
				return false;

			for ( int i = 0; i < Wheels.Count; i++ )
				if ( Wheels[i].IsOnGround ) return true;
			return false;
		}
	}
	public bool IsOnGroundAll
	{
		get
		{
			if ( Wheels is null || Wheels.Count == 0 )
				return false;

			for ( int i = 0; i < Wheels.Count; i++ )
				if ( !Wheels[i].IsOnGround ) return false;
			return true;
		}
	}
	public bool IsOnGroundHalf
	{
		get
		{
			if ( Wheels is null || Wheels.Count == 0 )
				return false;

			int count = 0;
			for ( int i = 0; i < Wheels.Count; i++ )
				if ( Wheels[i].IsOnGround ) count++;
			return count > Wheels.Count / 2;
		}
	}

	public List<VeloXWheel> FindWheels() => [.. Components.GetAll<VeloXWheel>()];

	[Button]
	public void SetupWheels()
	{
		Wheels = FindWheels();
	}
}
