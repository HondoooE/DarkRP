// Created by Crowbar 0.68

$modelname "blacknecro/ledboard60.mdl"

$bodygroup "studio"
{
	studio "ledboard60.smd"
}


$surfaceprop "plastic"

$contents "solid"

$illumposition 5 -2.5 32.5

$cdmaterials "models\debug\"

$texturegroup "skinfamilies"
{
	{ "debugwhite" }
}

$cbox 0 0 0 0 0 0

$bbox -30.25 -0.25 -0.25 35.25 10.25 65.25

$definebone "Extrude-NURBS" "" 0 0 0 0 0 0 0 0 0 0 0 0


$sequence "idle" {
	"ledboard60_anims\idle.smd"
	fadein 0.2
	fadeout 0.2
	fps 1
	loop
}

$collisionmodel "ledboard60_physics.smd"
{
	$mass 30
	$inertia 1
	$damping 0
	$rotdamping 0
	$rootbone " "

}

$keyvalues
{
	prop_data 
	{
		"base"		"Plastic.Small"
	}
}
