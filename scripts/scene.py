import unreal

def log(m): unreal.log("SCENE: " + str(m))

asset = unreal.EditorAssetLibrary
tools = unreal.AssetToolsHelpers.get_asset_tools()
lvl = unreal.get_editor_subsystem(unreal.LevelEditorSubsystem)
act = unreal.get_editor_subsystem(unreal.EditorActorSubsystem)
sm_sub = unreal.get_editor_subsystem(unreal.StaticMeshEditorSubsystem)

lvl.new_level("/Game/Maps/Scene")
log("new level created")

# Nanite-enabled copies of engine basic shapes
meshes = {}
for n in ("Cube", "Sphere", "Cylinder", "Cone"):
    dst = "/Game/Meshes/SM_" + n
    if not asset.does_asset_exist(dst):
        asset.duplicate_asset("/Engine/BasicShapes/" + n, dst)
    m = asset.load_asset(dst)
    try:
        ns = m.get_editor_property("nanite_settings")
        ns.enabled = True
        if sm_sub is not None:
            sm_sub.set_nanite_settings(m, ns, True)
        else:
            m.set_editor_property("nanite_settings", ns)
        asset.save_loaded_asset(m)
        log("nanite on for %s (verify: %s)" % (n, m.get_editor_property("nanite_settings").enabled))
    except Exception as e:
        log("nanite FAILED for %s: %s" % (n, e))
    meshes[n] = m

mel = unreal.MaterialEditingLibrary
base_path = "/Game/Materials/M_Solid"
if not asset.does_asset_exist(base_path):
    base = tools.create_asset("M_Solid", "/Game/Materials", unreal.Material, unreal.MaterialFactoryNew())
    col = mel.create_material_expression(base, unreal.MaterialExpressionVectorParameter, -400, 0)
    col.set_editor_property("parameter_name", "Color")
    col.set_editor_property("default_value", unreal.LinearColor(0.5, 0.5, 0.5, 1))
    rough = mel.create_material_expression(base, unreal.MaterialExpressionScalarParameter, -400, 200)
    rough.set_editor_property("parameter_name", "Rough")
    rough.set_editor_property("default_value", 0.5)
    metal = mel.create_material_expression(base, unreal.MaterialExpressionScalarParameter, -400, 300)
    metal.set_editor_property("parameter_name", "Metal")
    metal.set_editor_property("default_value", 0.0)
    mel.connect_material_property(col, "", unreal.MaterialProperty.MP_BASE_COLOR)
    mel.connect_material_property(rough, "", unreal.MaterialProperty.MP_ROUGHNESS)
    mel.connect_material_property(metal, "", unreal.MaterialProperty.MP_METALLIC)
    base.set_editor_property("used_with_nanite", True)
    mel.recompile_material(base)
    asset.save_loaded_asset(base)
parent = asset.load_asset(base_path)
log("parent material: %s" % parent)

def make_mat(name, color, rough=0.5, metal=0.0):
    path = "/Game/Materials/MI_" + name
    if asset.does_asset_exist(path):
        return asset.load_asset(path)
    mic = tools.create_asset("MI_" + name, "/Game/Materials", unreal.MaterialInstanceConstant, unreal.MaterialInstanceConstantFactoryNew())
    mic.set_editor_property("parent", parent)
    mel.set_material_instance_vector_parameter_value(mic, "Color", unreal.LinearColor(*color))
    mel.set_material_instance_scalar_parameter_value(mic, "Rough", rough)
    mel.set_material_instance_scalar_parameter_value(mic, "Metal", metal)
    asset.save_loaded_asset(mic)
    return mic

mats = {
    "Floor": make_mat("Floor", (0.18, 0.17, 0.16, 1), 0.8),
    "Red": make_mat("Red", (0.75, 0.04, 0.03, 1), 0.25),
    "Gold": make_mat("Gold", (1.0, 0.62, 0.1, 1), 0.2, 1.0),
    "Blue": make_mat("Blue", (0.04, 0.15, 0.8, 1), 0.15),
    "White": make_mat("White", (0.85, 0.85, 0.85, 1), 0.6),
}

def spawn_mesh(shape, mat, loc, scale, rot=(0, 0, 0)):
    a = act.spawn_actor_from_class(unreal.StaticMeshActor, unreal.Vector(*loc), unreal.Rotator(*rot))
    c = a.static_mesh_component
    c.set_static_mesh(meshes[shape])
    c.set_material(0, mats[mat])
    a.set_actor_scale3d(unreal.Vector(*scale))
    return a

spawn_mesh("Cube", "Floor", (0, 0, -10), (40, 40, 0.2))
spawn_mesh("Cube", "White", (700, 0, 250), (0.3, 12, 5))          # back wall
spawn_mesh("Sphere", "Red", (350, -180, 80), (1.6, 1.6, 1.6))
spawn_mesh("Sphere", "Gold", (300, 40, 80), (1.6, 1.6, 1.6))
spawn_mesh("Sphere", "Blue", (360, 260, 80), (1.6, 1.6, 1.6))
spawn_mesh("Cylinder", "White", (150, -60, 70), (0.8, 0.8, 1.4))
spawn_mesh("Cone", "Gold", (140, 150, 60), (1.0, 1.0, 1.2))

sun = act.spawn_actor_from_class(unreal.DirectionalLight, unreal.Vector(0, 0, 500), unreal.Rotator(0, -28, 40))
sun.get_component_by_class(unreal.DirectionalLightComponent).set_editor_property("intensity", 8.0)
act.spawn_actor_from_class(unreal.SkyAtmosphere, unreal.Vector(0, 0, 0))
sky = act.spawn_actor_from_class(unreal.SkyLight, unreal.Vector(0, 0, 300))
sky.get_component_by_class(unreal.SkyLightComponent).set_editor_property("real_time_capture", True)
act.spawn_actor_from_class(unreal.ExponentialHeightFog, unreal.Vector(0, 0, 0))

pp = act.spawn_actor_from_class(unreal.PostProcessVolume, unreal.Vector(0, 0, 0))
pp.set_editor_property("unbound", True)
s = pp.get_editor_property("settings")
try:
    s.set_editor_property("override_dynamic_global_illumination_method", True)
    s.set_editor_property("dynamic_global_illumination_method", unreal.DynamicGlobalIlluminationMethod.LUMEN)
    s.set_editor_property("override_reflection_method", True)
    s.set_editor_property("reflection_method", unreal.ReflectionMethod.LUMEN)
    s.set_editor_property("override_auto_exposure_method", True)
    s.set_editor_property("auto_exposure_method", unreal.AutoExposureMethod.AEM_MANUAL)
    s.set_editor_property("override_auto_exposure_bias", True)
    s.set_editor_property("auto_exposure_bias", 12.0)
    pp.set_editor_property("settings", s)
    log("post process set (Lumen GI + reflections)")
except Exception as e:
    log("post process FAILED: %s" % e)

act.spawn_actor_from_class(unreal.PlayerStart, unreal.Vector(-250, 0, 110), unreal.Rotator(0, 0, 0))

lvl.save_current_level()
unreal.EditorLoadingAndSavingUtils.save_dirty_packages(True, True)
log("SCENE_OK")
