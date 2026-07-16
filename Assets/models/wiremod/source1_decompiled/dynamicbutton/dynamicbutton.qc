// Created by Crowbar 0.68

$modelname "bull\DynamicButton.mdl"

$staticprop

$bodygroup "mybody"
{
	studio "DynamicButton.smd"
}


$surfaceprop "plastic"

$contents "solid"

$illumposition 0 0 0.779

$cdmaterials "bull\"

$texturegroup "skinfamilies"
{
	{ "dynamic_button_clean" }
}

$cbox 0 0 0 0 0 0

$bbox -3.4 -3.4 -0.25 3.4 3.4 1.807

$definebone "static_prop" "" 0 0 0 0 0 0 0 0 0 0 0 0


$sequence "idle" {
	"dynamicbutton_anims\idle.smd"
	fadein 0.2
	fadeout 0.2
	fps 15
	loop
}

$collisionmodel "dynamicbutton_physics.smd"
{
	$mass 1
	$inertia 1
	$damping 0
	$rotdamping 0
	$rootbone " "
	$concave
	$maxconvexpieces 1

}
