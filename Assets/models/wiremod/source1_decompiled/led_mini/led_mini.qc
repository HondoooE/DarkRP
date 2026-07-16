// Created by Crowbar 0.68

$modelname "fasteroid\led_mini.mdl"

$bodygroup "mybody"
{
	studio "led_mini.smd"
}


$surfaceprop "plastic"

$contents "solid"

$illumposition 0 0 0.916

$cdmaterials "beer\wiremod\"
$cdmaterials "lights\"
$cdmaterials "wingf0x\"

$texturegroup "skinfamilies"
{
	{ "seethrough_plastic" "gate_metal" "white" }
}

$cbox 0 0 0 0 0 0

$bbox -1.403 -1.403 -1.658 1.403 1.403 4.636

$definebone "root" "" 0 0 0 0 0 0 0 0 0 0 0 0


$sequence "idle" {
	"led_mini_anims\idle.smd"
	fadein 0.2
	fadeout 0.2
	fps 30
}

$collisionmodel "led_mini_physics.smd"
{
	$mass 1
	$inertia 1
	$damping 0
	$rotdamping 0
	$rootbone " "

}
