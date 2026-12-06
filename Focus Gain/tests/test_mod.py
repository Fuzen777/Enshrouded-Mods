"""Runs Focus Gain's mod.lua against a fake Shroudforge asset API: checks the raised values for tools and
weapons, that other configs stay untouched, the multiplier limits, the felling axe special range (box hits),
that the pickaxe special, its dig program, template and the impact registry stay untouched (the Pickaxe Special
Range setting was dropped in 1.0.5, even a value left over from 1.0.4 does nothing), and the log lines.

Needs lupa (Lua for Python): py -m pip install lupa, or point PYTHONPATH at a folder that has it."""
import pathlib
import struct

try:
    import lupa.lua54 as lupa
except ImportError as error:
    raise SystemExit("needs lupa: py -m pip install lupa") from error

MOD = pathlib.Path(__file__).resolve().parents[1] / "src" / "tool-focus" / "src" / "mod.lua"
FAKE = r"""
local function focusConfig(v)
  return {type = "keen::impact::Sint32ImpactConfig", value = {configId = {value = 1236200858}, value = v}}
end
local function otherConfig(id, v)
  return {type = "keen::impact::Sint32ImpactConfig", value = {configId = {value = id}, value = v}}
end
AXE_SPECIAL = "d4d9492f-5722-4de9-a0ea-9fcf4a5bcc5e"
PICKAXE_SPECIAL = "64d56b3c-7700-4590-8e53-9959b7d1711c"
SWING = "673a64e1-3536-4df8-ba4a-76c33d1778ee"
DIG_TEMPLATE = "36563547-f41f-4131-b996-384c213aeb06"
DIG_PROGRAM = "c3b8b9f6-7902-463c-84ac-4fb632f8d80c"
HIT_PROGRAM = "5528de51-1252-46b7-926d-68cb29666287"
ZERO = "00000000-0000-0000-0000-000000000000"
local function sequence(trigger, guid) return {triggeredBy = trigger, sequence = guid, requiredSkill = ZERO} end
local axeSequences = {sequence("Primary", SWING), sequence("SpecialAbility", AXE_SPECIAL)}
local pickaxeSequences = {sequence("Primary", SWING), sequence("SpecialAbility", PICKAXE_SPECIAL)}
local function item(name, configs, sequences)
  return {guid = name, data = {debugName = name, impactValues = {simple = configs, scaled = {}}, sequences = sequences or {}}}
end
fakeItems = {
  item("Tool_T0_Axe_Stone_Grassland", {otherConfig(1920827256, 3), focusConfig(3)}, axeSequences),
  item("Tool_T7_Axe_Celesthium_Ancientlands", {focusConfig(3), otherConfig(387218275, 45)}, axeSequences),
  item("Tool_T4_Pickaxe_Iron_Desert", {focusConfig(3)}, pickaxeSequences),
  item("Tool_T5_Pickaxe_Steel_Coldheights", {otherConfig(387218275, 30)}, pickaxeSequences),
  item("Weapon_T4_1H_Axe_01", {otherConfig(387218275, 20), focusConfig(5)}, {sequence("Heavy", AXE_SPECIAL)}),
  item("Weapon_T2_Staff_01", {focusConfig(3)}),
  item("Bow_T1_01", {focusConfig(3)}),
  item("Tool_Glider_T1", {}),
  {guid = "food", data = {debugName = "Food_Berry"}},
  {guid = "broken", data = {debugName = "Weapon_T1_Broken", impactValues = {simple = {{type = "keen::impact::Sint32ImpactConfig"}}}}},
}

local function box(x, y, z)
  return {type = "keen::ecs::BoxColliderData", value = {offset = {x = 0, y = 0, z = 0}, shape = {halfSize = {x = x, y = y, z = z}}}}
end
local function hit(colliders)
  return {type = "keen::actor::SpawnImpact", value = {impact = HIT_PROGRAM, templateReference = ZERO, colliderData = {dataArray = colliders}}}
end
local camera = {type = "keen::actor::CameraShakeEvent", value = {trauma = 0.4}}
fakeSequences = {
  [AXE_SPECIAL] = {guid = AXE_SPECIAL, data = {subSequences = {
    {name = "Attack_Player_Melee_SpecialAbility_WoodAxe_Chop_WhirlAttack", events = {
      camera,
      hit({box(3, 3, 0.5)}),
      hit({{type = "keen::ecs::SphereColliderData", value = {shape = {radius = 1}}}}),
      hit({box(3, 3, 0.5)}),
    }},
  }}},
  [PICKAXE_SPECIAL] = {guid = PICKAXE_SPECIAL, data = {subSequences = {
    {name = "Attack_Player_Melee_SpecialAbility_Pickaxe_Mine_Smash", events = {
      hit({box(0.2, 0.7, 0.2)}),
      {type = "keen::actor::SpawnEntityEvent", value = {templateReference = DIG_TEMPLATE}},
    }},
  }}},
}

local function impact(program) return {type = "keen::ecs::Impact", value = {program = program, programId = {value = 3328018601}, impactId = {id = 0}}} end
fakeTemplates = {
  {guid = DIG_TEMPLATE, data = {name = "Terraform_Attack_ActiveSkill", components = {{type = "keen::ecs::DoNotSave", value = {}}, impact(DIG_PROGRAM)}}},
  {guid = "11111111-2222-3333-4444-555555555555", data = {name = "Terraform_Other", components = {impact(DIG_PROGRAM)}}},
  {guid = "66666666-2222-3333-4444-555555555555", data = {name = "Arrow_Hit", components = {impact(HIT_PROGRAM)}}},
}

-- Program data: 465 bytes, RangeTerraforming::value = 2.5 (00 00 20 40) at offset 48, a marker byte 7 at 52.
local bytes = {}
for index = 1, 465 do bytes[index] = 0 end
bytes[51], bytes[52], bytes[53] = 0x20, 0x40, 7
local programData = bytes
local function variable(name, size, offset, typeHash)
  return {dbgName = name, configId = {value = 0}, type = {value = typeHash}, size = size, offsetInBytes = offset}
end
local layout = {variable("TerraformingType::value", 1, 0, 1211484649), variable("RangeTerraforming::value", 4, 48, 3902764048),
  variable("SpecialAbilityGain::value", 4, 80, 2556031774)}
fakePrograms = {[DIG_PROGRAM] = {guid = DIG_PROGRAM, data = {id = {value = 3328018601}, programGuid = DIG_PROGRAM,
  code = {11, 5, 30}, dataLayout = layout, data = programData}}}
fakeRegistry = {guid = "c4933fae-59c0-4b17-9482-669789d87e15", data = {programs = {HIT_PROGRAM, DIG_PROGRAM}}}

local byType = {["keen::ItemInfo"] = fakeItems, ["keen::ecs::TemplateResource"] = fakeTemplates,
  ["keen::ImpactRegistryResource"] = {fakeRegistry}}
local byGuid = {
  ["keen::actor::ActorSequenceResource"] = fakeSequences,
  ["keen::ecs::TemplateResource"] = {[DIG_TEMPLATE] = fakeTemplates[1]},
  ["keen::ImpactProgram"] = fakePrograms,
  ["keen::ImpactRegistryResource"] = {[fakeRegistry.guid] = fakeRegistry},
}
local function deepCopy(value)
  if type(value) ~= "table" then return value end
  local copy = {}
  for key, inner in pairs(value) do copy[key] = deepCopy(inner) end
  return copy
end
game = {
  guid = {hash = function(guid) local total = 0 for index = 1, #guid do total = (total * 31 + guid:byte(index)) % 4294967296 end return total end},
  assets = {
    get_resources_by_type = function(t) return assert(byType[t], "unexpected type " .. t) end,
    get_resource = function(guid, t) return assert(byGuid[t], "unexpected type " .. t)[guid] end,
    create_resource = function(value, t, guid, part)
      assert(part == 0 and byGuid[t][guid] == nil, "resource already exists")
      local resource = {guid = guid, data = deepCopy(value)}
      byGuid[t][guid] = resource
      return resource
    end,
  },
}
shroudforge = {log = {info = function(m) py_log(m) end}, settings = {get = function(k, d) return settings[k] or d end}}
loader = {features = {patch = true}}
"""


def run(settings):
    lua = lupa.LuaRuntime(unpack_returned_tuples=True)
    lines = []
    lua.globals().py_log = lambda message: lines.append(str(message))
    lua.execute(FAKE)
    lua.globals().settings = lua.table_from(settings)
    lua.execute(MOD.read_text(encoding="utf-8"))
    gains = {}
    for entry in lua.globals().fakeItems.values():
        name = entry.data.debugName
        if entry.data.impactValues is None:
            continue
        for config in entry.data.impactValues.simple.values():
            if config.value is not None:
                gains[(name, config.value.configId.value)] = config.value.value
    return lines, gains, lua


def box_sizes(lua, sequence):
    """Half sizes (x, y, z) of every box hit in a fake sequence, in event order."""
    sizes = []
    for sub in lua.globals().fakeSequences[sequence].data.subSequences.values():
        for event in sub.events.values():
            if event.type != "keen::actor::SpawnImpact":
                continue
            for collider in event.value.colliderData.dataArray.values():
                if collider.type == "keen::ecs::BoxColliderData":
                    half = collider.value.shape.halfSize
                    sizes.append((half.x, half.y, half.z))
    return sizes


def dig_radius(lua):
    """Radius in the dig program's data bytes."""
    raw = bytes(lua.globals().fakePrograms[DIG_PROGRAM].data.data.values())
    assert len(raw) == 465, len(raw)
    assert raw[52] == 7, "byte after the radius changed"
    return struct.unpack_from("<f", raw, 48)[0]


def template_programs(lua):
    """(program, programId) started by each fake template, by name."""
    started = {}
    for template in lua.globals().fakeTemplates.values():
        for component in template.data.components.values():
            if component.type == "keen::ecs::Impact":
                started[template.data.name] = (component.value.program, component.value.programId.value)
    return started


def registry(lua):
    return list(lua.globals().fakeRegistry.data.programs.values())


def check_pickaxe_untouched(lua):
    assert box_sizes(lua, PICKAXE_SPECIAL) == [(0.2, 0.7, 0.2)], "pickaxe hit box changed"
    assert list(lua.globals().fakePrograms.keys()) == [DIG_PROGRAM], "a program was added"
    assert dig_radius(lua) == 2.5, "dig program changed"
    started = template_programs(lua)
    assert started["Terraform_Attack_ActiveSkill"] == (DIG_PROGRAM, 3328018601), "dig template changed"
    assert started["Terraform_Other"] == (DIG_PROGRAM, 3328018601), "another template changed"
    assert registry(lua) == [HIT_PROGRAM, DIG_PROGRAM], registry(lua)


FOCUS = 1236200858
AXE_SPECIAL = "d4d9492f-5722-4de9-a0ea-9fcf4a5bcc5e"
PICKAXE_SPECIAL = "64d56b3c-7700-4590-8e53-9959b7d1711c"
DIG_PROGRAM = "c3b8b9f6-7902-463c-84ac-4fb632f8d80c"
HIT_PROGRAM = "5528de51-1252-46b7-926d-68cb29666287"
AXE_WARNING = ("the felling axe special is also used by 1 other items (Weapon_T4_1H_Axe_01), "
               "so their range changed too")

# Defaults: tools x3, weapons x2, felling axe special range x2; the pickaxe special keeps the game's own.
lines, gains, lua = run({})
print("\n".join(lines))
assert gains[("Tool_T0_Axe_Stone_Grassland", FOCUS)] == 9
assert gains[("Tool_T0_Axe_Stone_Grassland", 1920827256)] == 3, "other config changed"
assert gains[("Tool_T7_Axe_Celesthium_Ancientlands", FOCUS)] == 9
assert gains[("Tool_T7_Axe_Celesthium_Ancientlands", 387218275)] == 45
assert gains[("Tool_T4_Pickaxe_Iron_Desert", FOCUS)] == 9
assert gains[("Weapon_T4_1H_Axe_01", FOCUS)] == 10
assert gains[("Weapon_T4_1H_Axe_01", 387218275)] == 20, "other config changed"
assert gains[("Weapon_T2_Staff_01", FOCUS)] == 6
assert gains[("Bow_T1_01", FOCUS)] == 6
assert lines[0] == "tool focus x3: 2 felling axes and 1 pickaxes (3 -> 9)", lines[0]
assert lines[1] == ("weapon focus x2: 3 items (3 -> 6 on 2, e.g. Bow_T1_01, Weapon_T2_Staff_01; "
                    "5 -> 10 on 1, e.g. Weapon_T4_1H_Axe_01); name prefixes: Weapon 2, Bow 1"), lines[1]
assert lines[2] == "1 tools have no focus per hit value, left as they are: Tool_T5_Pickaxe_Steel_Coldheights", lines[2]
assert lines[3] == "special range: felling axes x2 (reach 3 m -> 6 m, 2 hits)", lines[3]
assert lines[4] == AXE_WARNING, lines[4]
assert lines[5].startswith("1 items could not be read or changed"), lines[5]
assert len(lines) == 6, lines
assert box_sizes(lua, AXE_SPECIAL) == [(6, 6, 0.5), (6, 6, 0.5)], box_sizes(lua, AXE_SPECIAL)
check_pickaxe_untouched(lua)

# Odd range steps; a Pickaxe Special Range left over from 1.0.4 does nothing.
lines, gains, lua = run({"fellingAxeSpecialRange": 2.5, "pickaxeSpecialRange": 1.5})
assert lines[3] == "special range: felling axes x2.5 (reach 3 m -> 7.5 m, 2 hits)", lines[3]
assert box_sizes(lua, AXE_SPECIAL) == [(7.5, 7.5, 0.5), (7.5, 7.5, 0.5)]
check_pickaxe_untouched(lua)

# x1 changes nothing, and the warning still shows who shares the felling axe special.
lines, gains, lua = run({"fellingAxeSpecialRange": 1})
assert lines[3] == "special range: felling axes x1 (game's own reach)", lines[3]
assert lines[4] == AXE_WARNING, lines[4]
assert box_sizes(lua, AXE_SPECIAL) == [(3, 3, 0.5), (3, 3, 0.5)]
check_pickaxe_untouched(lua)

# Limits: felling axe 1 to 4.
lines, gains, lua = run({"fellingAxeSpecialRange": 10, "pickaxeSpecialRange": 4})
assert box_sizes(lua, AXE_SPECIAL) == [(12, 12, 0.5), (12, 12, 0.5)], "axe range not capped at 4"
check_pickaxe_untouched(lua)
lines, gains, lua = run({"fellingAxeSpecialRange": 0.5})
assert box_sizes(lua, AXE_SPECIAL) == [(3, 3, 0.5), (3, 3, 0.5)], "axe range not raised to 1"

# Weapons x1 keeps the game's values, tools keep their own setting.
lines, gains, lua = run({"focusMultiplier": 5, "weaponFocusMultiplier": 1})
assert gains[("Tool_T4_Pickaxe_Iron_Desert", FOCUS)] == 15
assert gains[("Weapon_T4_1H_Axe_01", FOCUS)] == 5, "weapon changed at x1"
assert gains[("Bow_T1_01", FOCUS)] == 3, "weapon changed at x1"
assert lines[0] == "tool focus x5: 2 felling axes and 1 pickaxes (3 -> 15)", lines[0]
assert lines[1].startswith("weapon focus x1: 3 items (3 -> 3 on 2, e.g. Bow_T1_01, Weapon_T2_Staff_01; 5 -> 5 on 1"), lines[1]

# Limits: both settings are whole numbers from 1 to 20.
lines, gains, lua = run({"focusMultiplier": 50, "weaponFocusMultiplier": 0})
assert gains[("Tool_T4_Pickaxe_Iron_Desert", FOCUS)] == 60, "tool multiplier not capped at 20"
assert gains[("Weapon_T4_1H_Axe_01", FOCUS)] == 5, "weapon multiplier not raised to 1"
lines, gains, lua = run({"focusMultiplier": 1, "weaponFocusMultiplier": 2.7})
assert gains[("Tool_T4_Pickaxe_Iron_Desert", FOCUS)] == 3
assert gains[("Weapon_T4_1H_Axe_01", FOCUS)] == 10, "weapon multiplier not rounded down"
assert lines[0] == "tool focus x1: 2 felling axes and 1 pickaxes (3 -> 3)", lines[0]
print("OK")
