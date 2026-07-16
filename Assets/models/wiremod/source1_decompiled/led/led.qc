// Created by Crowbar 0.68

$modelname "\led.mdl"

$bodygroup "Body"
{
	studio "led3.smd"
}


$surfaceprop "metal"

$contents "solid"

$illumposition 0 0 -0.041

$cdmaterials "models\\"

$texturegroup "skinfamilies"
{
	{ "black" }
}

$cbox 0 0 0 0 0 0

$bbox -0.656 -0.651 -0.606 0.713 0.651 0.523

$definebone "joint0" "" 0 0 0 0 0 0 0 0 0 0 0 0


$sequence "Idle" {
	"led_anims\Idle.smd"
	activity "ACT_IDLE" 1
	fadein 0.2
	fadeout 0.2
	fps 30
}

$collisionmodel "led_physics.smd"
{
	$mass 1
	$inertia 1
	$damping 0
	$rotdamping 0
	$rootbone " "
	$concave
	$maxconvexpieces 1

}

$keyvalues
mdlkeyvalue
{
	prop_data
	{
		"base"		"metal.small"
	}
}
