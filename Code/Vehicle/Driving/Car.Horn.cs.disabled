namespace Sandbox.Driving;

public sealed partial class Car
{
	[Saved( Name = "Horn" ), Property, Sync, ResourceType( "vsnd" )] public string HornSound { get; set; } = "sounds/horns/car_horn_med_9.vsnd";

	private SoundHandle _hornHandle;
	private void UpdateHorn()
	{

		if ( Input.Pressed( "Horn" ) )
		{
			StartHorn();
		}
		else if ( _hornHandle.IsValid() && Input.Released( "Horn" ) )
		{
			StopHorn();
		}
	}

	[Rpc.Broadcast]
	private void StartHorn()
	{
		if ( Application.IsHeadless )
			return;
		if ( !_hornHandle.IsValid() )
			_hornHandle = Sound.PlayFile( SoundFile.Load( HornSound ) );
		if ( _hornHandle.IsValid() )
		{
			_hornHandle.TargetMixer = Audio.Mixer.FindMixerByName( "Car" );
			_hornHandle.Parent = GameObject;
			_hornHandle.FollowParent = true;
			_hornHandle.Position = WorldPosition;
		}
	}

	[Rpc.Broadcast]
	private void StopHorn()
	{
		if ( Application.IsHeadless )
			return;

		_hornHandle?.Stop();
	}


}
