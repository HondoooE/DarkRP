
namespace Sandbox;

[AssetType( Name = "Passenger Preset", Extension = "psngr", Category = "taxi" )]
[Icon( "accessibility" )]
public sealed class PassengerPreset : GameResource
{

	[Property, ResourceType( "vmdl" )] public string Model { get; set; } = "models/citizen_human/citizen_human_male.vmdl";
	[Property, Step( 0.01f ), Range( 0, 5 )] public float DeliveryBonus { get; set; } = 0.0f;
	[Property, Step( 0.01f ), Range( 0, 5 )] public float FastDeliveryBonus { get; set; } = 0.0f;
	[Property, Step( 0.01f ), Range( 1, 5 )] public float MaxAcceptableTimeMultiplier { get; set; } = 2.0f;
	[Property, Range( 0, 300 )] public float MinAcceptableSpeed { get; set; } = 0f;
	[Property, Range( 0, 300 )] public float MaxAcceptableSpeed { get; set; } = 0f;
	[Property] public List<Clothing> Clothings { get; set; } = [];
	[Property] public string DeliveryMessage { get; set; } = "";
	[Property] public string PickupMessage { get; set; } = "";
}
