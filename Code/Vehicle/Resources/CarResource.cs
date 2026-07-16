using System.Text.Json.Serialization;

namespace Sandbox;

[AssetType( Name = "Car", Extension = "car", Category = "cars" )]
[Icon( "directions_car" )]
public sealed class CarResource : GameResource
{
	[Property] public string Name { get; set; } = "Car";
	[Property] public int Price { get; set; }
	[Property] public bool IsNew { get; set; }
	[Property] public bool CanBuy { get; set; } = true;
	[Property] public PrefabFile Prefab { get; set; }

	[JsonIgnore]
	public string PrefabPath => Prefab?.ResourcePath;

	[JsonIgnore]
	public int Horsepower
	{
		get
		{
			if ( Prefab is null ) return 0;
			var go = GameObject.GetPrefab( PrefabPath );
			if ( go.Components.TryGet<VeloX.VeloXBase>( out var vx ) && vx.Engine.IsValid() )
				return (int)vx.Engine.MaxPowerHP;
			return 0;
		}
	}

	public static IReadOnlyList<CarResource> All => ResourceLibrary.GetAll<CarResource>().ToList();
}
