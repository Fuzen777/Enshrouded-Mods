-- Focus Gain (called Tool Focus until 1.0.1, id tool-focus): multiplies the focus that felling axes and
-- pickaxes give per hit by the "Tool Focus Multiplier" setting, and the focus of every other item that gives
-- focus per hit (weapons) by the "Weapon Focus Multiplier" setting. Since 1.0.3 it also widens the reach of the
-- felling axe special ability ("Felling Axe Special Range").
-- Focus is the game's SpecialAbility attribute. Each weapon and tool carries its focus per hit as an
-- impact config in keen::ItemInfo.impactValues.simple (a Sint32ImpactConfig, configId 1236200858), which the
-- hit programs read through their SpecialAbilityGain::value variable. Felling axes and pickaxes carry 3.
-- The felling axe special (sequence Attack_Player_Melee_SpecialAbility_WoodAxe_Chop_WhirlAttack) is a spin
-- whose SpawnImpact events each hit with a box collider of half size 3 x 3 x 0.5 m centred on the player, so it
-- reaches 3 m. A Pickaxe Special Range setting (1.0.3 and 1.0.4) didn't work in game and was dropped in
-- 1.0.5, so the pickaxe smash keeps the game's own dig radius (see CHANGES.md).
-- Runs in Shroudforge's startup asset pass, so a changed setting applies on the next game start.

local FOCUS_GAIN_CONFIG_ID = 1236200858
local FOCUS_GAIN_CONFIG_TYPE = "keen::impact::Sint32ImpactConfig"
local TOOL_DEFAULT_MULTIPLIER = 3
local WEAPON_DEFAULT_MULTIPLIER = 2
local HIGHEST_MULTIPLIER = 20
local HIGHEST_SINT32 = 2147483647
local EXAMPLES_PER_CHANGE = 3

local AXE_RANGE_DEFAULT_MULTIPLIER = 2
local AXE_RANGE_HIGHEST_MULTIPLIER = 4
local SPECIAL_ABILITY_TRIGGER = "SpecialAbility"
local SEQUENCE_TYPE = "keen::actor::ActorSequenceResource"
local SPAWN_IMPACT_EVENT = "keen::actor::SpawnImpact"
local BOX_COLLIDER = "keen::ecs::BoxColliderData"
local ZERO_GUID = "00000000-0000-0000-0000-000000000000"
local OTHER_USER_EXAMPLES = 5

-- Felling axes are Tool_T0_Axe_Stone_Grassland to Tool_T7_Axe_Celesthium_Ancientlands (category Tools),
-- pickaxes Tool_T0_Pickaxe_... to Tool_T7_Pickaxe_... (category BuildTools).
local TOOL_KINDS = {
    {label = "felling axes", pattern = "^Tool_T%d+_Axe_"},
    {label = "pickaxes", pattern = "^Tool_T%d+_Pickaxe_"},
}

local function log(message)
    if shroudforge and shroudforge.log and shroudforge.log.info then
        shroudforge.log.info(message)
    else
        print("[Focus Gain] " .. message)
    end
end

local function setting(key, fallback)
    if shroudforge and shroudforge.settings and shroudforge.settings.get then
        return shroudforge.settings.get(key, fallback)
    end
    return fallback
end

-- A whole multiplier from 1 to HIGHEST_MULTIPLIER.
local function multiplierSetting(key, fallback)
    local requestedMultiplier = tonumber(setting(key, fallback)) or fallback
    return math.floor(math.max(1, math.min(HIGHEST_MULTIPLIER, requestedMultiplier)))
end

-- A range multiplier from 1 to AXE_RANGE_HIGHEST_MULTIPLIER (the F9 menu steps by 0.5).
local function rangeSetting(key)
    local requestedMultiplier = tonumber(setting(key, AXE_RANGE_DEFAULT_MULTIPLIER)) or AXE_RANGE_DEFAULT_MULTIPLIER
    return math.max(1, math.min(AXE_RANGE_HIGHEST_MULTIPLIER, requestedMultiplier))
end

-- Numbers may come back as userdata (64-bit values), so go through text.
local function number(value)
    if type(value) == "number" then return value end
    return tonumber(tostring(value))
end

-- A HashKey32 reads as {value = n}; accept a bare number too.
local function hashValue(hashKey)
    if type(hashKey) == "number" then return hashKey end
    local ok, value = pcall(function() return hashKey.value end)
    return ok and number(value) or nil
end

local function toolKindOf(debugName)
    for _, kind in ipairs(TOOL_KINDS) do
        if debugName:match(kind.pattern) then return kind end
    end
    return nil
end

-- Index of the focus gain config in impactValues.simple, or nil (also for an item without impact values).
local function findFocusGainIndex(data)
    local impactValues = data.impactValues
    local simpleConfigs = impactValues and impactValues.simple
    if not simpleConfigs then return nil end
    for index, entry in ipairs(simpleConfigs) do
        if tostring(entry.type) == FOCUS_GAIN_CONFIG_TYPE and hashValue(entry.value.configId) == FOCUS_GAIN_CONFIG_ID then
            return index
        end
    end
    return nil
end

-- Writes the new focus per hit and reads it back.
local function writeFocusGain(resource, data, index, newGain)
    -- Nested values may come back as copies, so every level is written back to its parent.
    local impactValues = data.impactValues
    local entries = {}
    for entryIndex, entry in ipairs(impactValues.simple) do entries[entryIndex] = entry end
    local focusEntry = entries[index]
    local focusConfig = focusEntry.value
    focusConfig.value = newGain
    focusEntry.value = focusConfig
    entries[index] = focusEntry
    impactValues.simple = entries
    data.impactValues = impactValues
    resource.data = data
    local writtenGain = tonumber(resource.data.impactValues.simple[index].value.value)
    if writtenGain ~= newGain then
        error(string.format("focus per hit reads %s after writing %d", tostring(writtenGain), newGain))
    end
end

-- How many items went from each original focus per hit to its new one, with a few example names.
local function recordChange(changes, originalGain, newGain, debugName)
    local key = string.format("%d -> %d", originalGain, newGain)
    local change = changes[key]
    if not change then
        change = {text = key, originalGain = originalGain, newGain = newGain, count = 0, names = {}}
        changes[key] = change
    end
    change.count = change.count + 1
    change.names[#change.names + 1] = debugName
end

local function sortedChanges(changes)
    local list = {}
    for _, change in pairs(changes) do list[#list + 1] = change end
    table.sort(list, function(left, right)
        if left.originalGain ~= right.originalGain then return left.originalGain < right.originalGain end
        return left.newGain < right.newGain
    end)
    return list
end

-- Special ranges -----------------------------------------------------------------------------------------

local function guidText(value)
    return tostring(value):lower()
end

local function isSetGuid(guid)
    return guid:match("^%x+%-%x+%-%x+%-%x+%-%x+$") ~= nil and guid ~= ZERO_GUID
end

-- Copies an array read from the game data into a plain Lua table, so it can be changed and written back.
local function arrayCopy(array)
    local copy = {}
    for index, entry in ipairs(array or {}) do copy[index] = entry end
    return copy
end

local function metres(value)
    return string.format("%g m", math.floor(value * 100 + 0.5) / 100)
end

local function multiplierText(multiplier)
    return string.format("x%g", multiplier)
end

-- Item names that use each action sequence, from the one item pass.
local sequenceUsers = {}

local function recordSequenceUsers(data, debugName)
    for _, entry in ipairs(data.sequences or {}) do
        local sequenceGuid = guidText(entry.sequence)
        local users = sequenceUsers[sequenceGuid]
        if not users then
            users = {}
            sequenceUsers[sequenceGuid] = users
        end
        users[#users + 1] = debugName
    end
end

-- The special ability sequence of each tool kind, as found on the tools themselves.
local toolSpecialSequences = {}

local function recordToolSpecial(data, kind)
    for _, entry in ipairs(data.sequences or {}) do
        if tostring(entry.triggeredBy) == SPECIAL_ABILITY_TRIGGER then
            local sequenceGuid = guidText(entry.sequence)
            if isSetGuid(sequenceGuid) then
                local sequences = toolSpecialSequences[kind.label]
                if not sequences then
                    sequences = {}
                    toolSpecialSequences[kind.label] = sequences
                end
                sequences[sequenceGuid] = true
            end
        end
    end
end

local function sortedKeys(set)
    local keys = {}
    for key in pairs(set or {}) do keys[#keys + 1] = key end
    table.sort(keys)
    return keys
end

-- "also used by 2 other items: A, B" for the items using a sequence that aren't of the given tool kind.
local function otherSequenceUsers(sequenceGuid, kind)
    local others = {}
    for _, name in ipairs(sequenceUsers[sequenceGuid] or {}) do
        if not name:match(kind.pattern) then others[#others + 1] = name end
    end
    if #others == 0 then return nil end
    table.sort(others)
    local examples = {}
    for index = 1, math.min(OTHER_USER_EXAMPLES, #others) do examples[index] = others[index] end
    return string.format("%d other items (%s)", #others, table.concat(examples, ", "))
end

-- Felling axe: scales the width and height of every box hit the special spawns (the 1 m thickness stays).
-- Returns the original and new reach (the half width) and how many hits changed.
local function widenBoxHits(sequenceGuid, multiplier)
    local resource = game.assets.get_resource(sequenceGuid, SEQUENCE_TYPE)
    if not resource then error("sequence " .. sequenceGuid .. " not found", 0) end
    local data = resource.data
    local subSequences = arrayCopy(data.subSequences)
    local originalReach, newReach
    local changedHits = {}
    for subIndex, subSequence in ipairs(subSequences) do
        local events = arrayCopy(subSequence.events)
        local subChanged = false
        for eventIndex, event in ipairs(events) do
            local eventValue = tostring(event.type) == SPAWN_IMPACT_EVENT and event.value
            local colliderData = eventValue and eventValue.colliderData
            if colliderData then
                local colliders = arrayCopy(colliderData.dataArray)
                local eventChanged = false
                for colliderIndex, collider in ipairs(colliders) do
                    if tostring(collider.type) == BOX_COLLIDER then
                        local colliderValue = collider.value
                        local shape = colliderValue.shape
                        local halfSize = shape.halfSize
                        local originalX, originalY = number(halfSize.x), number(halfSize.y)
                        originalReach = originalReach or originalX
                        halfSize.x = originalX * multiplier
                        halfSize.y = originalY * multiplier
                        newReach = newReach or halfSize.x
                        shape.halfSize = halfSize
                        colliderValue.shape = shape
                        collider.value = colliderValue
                        colliders[colliderIndex] = collider
                        changedHits[#changedHits + 1] = {
                            subIndex = subIndex, eventIndex = eventIndex, colliderIndex = colliderIndex,
                            x = originalX * multiplier, y = originalY * multiplier,
                        }
                        eventChanged = true
                    end
                end
                if eventChanged then
                    colliderData.dataArray = colliders
                    eventValue.colliderData = colliderData
                    event.value = eventValue
                    events[eventIndex] = event
                    subChanged = true
                end
            end
        end
        if subChanged then
            subSequence.events = events
            subSequences[subIndex] = subSequence
        end
    end
    if #changedHits == 0 then error("no box hits found", 0) end
    data.subSequences = subSequences
    resource.data = data

    -- Read back through a fresh lookup.
    local written = game.assets.get_resource(sequenceGuid, SEQUENCE_TYPE).data
    for _, hit in ipairs(changedHits) do
        local halfSize = written.subSequences[hit.subIndex].events[hit.eventIndex].value.colliderData
            .dataArray[hit.colliderIndex].value.shape.halfSize
        if math.abs(number(halfSize.x) - hit.x) > 0.001 or math.abs(number(halfSize.y) - hit.y) > 0.001 then
            error(string.format("a box hit reads %s x %s after writing %s x %s", tostring(halfSize.x),
                tostring(halfSize.y), tostring(hit.x), tostring(hit.y)), 0)
        end
    end
    return originalReach, newReach, #changedHits
end

-- Main ---------------------------------------------------------------------------------------------------

if not loader.features.patch then
    error("Focus Gain needs the asset patch capability (loader.features.patch)")
end

local toolMultiplier = multiplierSetting("focusMultiplier", TOOL_DEFAULT_MULTIPLIER)
local weaponMultiplier = multiplierSetting("weaponFocusMultiplier", WEAPON_DEFAULT_MULTIPLIER)
local axeRangeMultiplier = rangeSetting("fellingAxeSpecialRange")

local toolCounts, toolChanges, withoutFocusGain, failures = {}, {}, {}, {}
local weaponCount, weaponChanges, weaponNamePrefixes = 0, {}, {}

for _, resource in ipairs(game.assets.get_resources_by_type("keen::ItemInfo") or {}) do
    -- One odd item must not fail the whole asset pass (that would roll back every asset mod).
    local ok, err = pcall(function()
        local data = resource.data
        local debugName = tostring(data.debugName or "")
        local kind = toolKindOf(debugName)

        -- Which items use which action, for the felling axe special range below.
        local sequencesOk, sequencesErr = pcall(function()
            recordSequenceUsers(data, debugName)
            if kind then recordToolSpecial(data, kind) end
        end)
        if not sequencesOk and kind then failures[#failures + 1] = tostring(sequencesErr) end

        local index = findFocusGainIndex(data)
        if not index then
            if kind then withoutFocusGain[#withoutFocusGain + 1] = debugName end
            return
        end

        local multiplier = kind and toolMultiplier or weaponMultiplier
        local originalGain = tonumber(data.impactValues.simple[index].value.value) or 0
        local newGain = math.min(HIGHEST_SINT32, originalGain * multiplier)
        if newGain ~= originalGain then
            writeFocusGain(resource, data, index, newGain)
        end

        if kind then
            toolCounts[kind.label] = (toolCounts[kind.label] or 0) + 1
            recordChange(toolChanges, originalGain, newGain, debugName)
        else
            weaponCount = weaponCount + 1
            recordChange(weaponChanges, originalGain, newGain, debugName)
            local namePrefix = debugName:match("^([^_]+)") or debugName
            weaponNamePrefixes[namePrefix] = (weaponNamePrefixes[namePrefix] or 0) + 1
        end
    end)
    if not ok then failures[#failures + 1] = tostring(err) end
end

-- Tools: "tool focus x3: 8 felling axes and 8 pickaxes (3 -> 9)"
local toolCountTexts = {}
for _, kind in ipairs(TOOL_KINDS) do
    toolCountTexts[#toolCountTexts + 1] = string.format("%d %s", toolCounts[kind.label] or 0, kind.label)
end
local toolChangeTexts = {}
for _, change in ipairs(sortedChanges(toolChanges)) do toolChangeTexts[#toolChangeTexts + 1] = change.text end
log(string.format("tool focus x%d: %s (%s)", toolMultiplier, table.concat(toolCountTexts, " and "),
    #toolChangeTexts > 0 and table.concat(toolChangeTexts, ", ") or "nothing changed"))

-- Every other item: "weapon focus x2: 140 items (3 -> 6 on 120, e.g. A, B, C; ...); name prefixes: Weapon 140"
local weaponChangeTexts = {}
for _, change in ipairs(sortedChanges(weaponChanges)) do
    table.sort(change.names)
    local examples = {}
    for exampleIndex = 1, math.min(EXAMPLES_PER_CHANGE, #change.names) do examples[exampleIndex] = change.names[exampleIndex] end
    weaponChangeTexts[#weaponChangeTexts + 1] = string.format("%s on %d, e.g. %s", change.text, change.count,
        table.concat(examples, ", "))
end
local prefixList = {}
for namePrefix, count in pairs(weaponNamePrefixes) do prefixList[#prefixList + 1] = {name = namePrefix, count = count} end
table.sort(prefixList, function(left, right)
    if left.count ~= right.count then return left.count > right.count end
    return left.name < right.name
end)
local prefixTexts = {}
for _, prefix in ipairs(prefixList) do prefixTexts[#prefixTexts + 1] = string.format("%s %d", prefix.name, prefix.count) end
log(string.format("weapon focus x%d: %d items (%s)%s", weaponMultiplier, weaponCount,
    #weaponChangeTexts > 0 and table.concat(weaponChangeTexts, "; ") or "nothing changed",
    #prefixTexts > 0 and ("; name prefixes: " .. table.concat(prefixTexts, ", ")) or ""))

if #withoutFocusGain > 0 then
    log(string.format("%d tools have no focus per hit value, left as they are: %s", #withoutFocusGain,
        table.concat(withoutFocusGain, ", ")))
end

-- Felling axe special range: "special range: felling axes x2 (reach 3 m -> 6 m, 7 hits)"
local rangeTexts, rangeWarnings = {}, {}
local axeKind = TOOL_KINDS[1]

local axeSequences = sortedKeys(toolSpecialSequences[axeKind.label])
if #axeSequences == 0 then
    rangeTexts[#rangeTexts + 1] = "felling axes: no special ability found"
end
for _, sequenceGuid in ipairs(axeSequences) do
    if axeRangeMultiplier == 1 then
        rangeTexts[#rangeTexts + 1] = "felling axes x1 (game's own reach)"
    else
        local ok, originalReach, newReach, hitCount = pcall(widenBoxHits, sequenceGuid, axeRangeMultiplier)
        if ok then
            rangeTexts[#rangeTexts + 1] = string.format("felling axes %s (reach %s -> %s, %d hits)",
                multiplierText(axeRangeMultiplier), metres(originalReach), metres(newReach), hitCount)
        else
            rangeTexts[#rangeTexts + 1] = "felling axes: left as they are, " .. tostring(originalReach)
        end
    end
    local others = otherSequenceUsers(sequenceGuid, axeKind)
    if others then
        rangeWarnings[#rangeWarnings + 1] = "the felling axe special is also used by " .. others
    end
end

log("special range: " .. table.concat(rangeTexts, ", "))
for _, warning in ipairs(rangeWarnings) do log(warning .. ", so their range changed too") end

if #failures > 0 then
    log(string.format("%d items could not be read or changed, first error: %s", #failures, failures[1]))
end
