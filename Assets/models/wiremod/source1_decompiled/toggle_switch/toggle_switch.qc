// Created by Crowbar 0.68

$modelname "bull/buttons/toggle_switch.mdl"

$bodygroup "studio"
{
	studio "toggle_switch.smd"
}


$surfaceprop "default"

$contents "solid"

$illumposition 0 0 1.38

$cdmaterials "bull\buttons\"

$texturegroup "skinfamilies"
{
	{ "toggle_switch" }
}

$cbox 0 0 0 0 0 0

$bbox -1.441 -1.441 -0.25 1.441 1.441 3.115

$definebone "base" "" -1 0 0 0 0 90.000037 0 0 0 0 0 0
$definebone "switch" "base" 1 0 0 0.000057 75.000006 -89.999982 0 0 0 0 0 0


$sequence "idle" {
	"toggle_switch_anims\idle.smd"
	fadein 0.2
	fadeout 0.2
	fps 1
}

$sequence "on" {
	"toggle_switch_anims\on.smd"
	fadein 0.2
	fadeout 0.2
	fps 1
}

$collisionmodel "toggle_switch_physics.smd"
{
	$mass 1
	$inertia 1
	$damping 0
	$rotdamping 0
	$rootbone " "

}
