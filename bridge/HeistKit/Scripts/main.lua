local source = debug.getinfo(1, "S").source:sub(2)
local directory = source:match("^(.*)[/\\][^/\\]+$") or "."
local base = directory .. "/"
local practiceFile = base .. "practice.tsv"
local outputFile = base .. "status.tsv"

local sys = StaticFindObject("/Script/Engine.Default__KismetSystemLibrary")
local gameplay = StaticFindObject("/Script/Engine.Default__GameplayStatics")
local session, lastCommand = "", ""
local started = os.time()
local walk, jump, protected = 1, 1, false
local original
local pending = false
local lastError = ""

local function valid(object)
    return object ~= nil and object:IsValid()
end

local function safe(callback)
    local success, result = pcall(callback)
    if success then return result end
end

local function clean(text)
    return text:gsub("[\t\r\n]", " ")
end

local function restore()
    if original and valid(original.pawn) and valid(original.move) then
        local saved = original
        safe(function()
            if saved.move.MaxWalkSpeed == saved.walkApplied then saved.move.MaxWalkSpeed = saved.walk end
            if saved.move.JumpZVelocity == saved.jumpApplied then saved.move.JumpZVelocity = saved.jump end
            saved.pawn.bCanBeDamaged = saved.damage
        end)
    end
    original = nil
    walk, jump, protected = 1, 1, false
end

local function updatePractice(pawn)
    if not original then
        local movement = pawn.CharacterMovement
        if not valid(movement) then return end
        original = {
            pawn = pawn, move = movement, walk = movement.MaxWalkSpeed,
            jump = movement.JumpZVelocity, damage = pawn.bCanBeDamaged
        }
    end
    local file = io.open(practiceFile, "r")
    if file then
        local command = file:read("*l") or ""
        file:close()
        if command ~= lastCommand then
            lastCommand = command
            local marker, _, nextWalk, nextJump, nextProtection =
                command:match("^([^\t]+)\t(%d+)\t([%d%.]+)\t([%d%.]+)\t([01])$")
            local w, j = tonumber(nextWalk), tonumber(nextJump)
            if marker == session and w and j and w >= 1 and w <= 3 and j >= 1 and j <= 3 then
                walk, jump, protected = w, j, nextProtection == "1"
            end
        end
    end
    local movement = original.move
    if movement.MaxWalkSpeed ~= original.walkApplied then original.walk = movement.MaxWalkSpeed end
    if movement.JumpZVelocity ~= original.jumpApplied then original.jump = movement.JumpZVelocity end
    if original.pawn.bCanBeDamaged ~= original.damageApplied then original.damage = original.pawn.bCanBeDamaged end
    local speed, height = original.walk * walk, original.jump * jump
    local damage = original.damage and not protected
    if movement.MaxWalkSpeed ~= speed then movement.MaxWalkSpeed = speed end
    if movement.JumpZVelocity ~= height then movement.JumpZVelocity = height end
    if original.pawn.bCanBeDamaged ~= damage then original.pawn.bCanBeDamaged = damage end
    original.walkApplied, original.jumpApplied, original.damageApplied =
        movement.MaxWalkSpeed, movement.JumpZVelocity, original.pawn.bCanBeDamaged
end

local function bagContents()
    local bags = {}
    for _, item in ipairs(FindAllOf("Money_base_C") or {}) do
        if valid(item) then
            local parent = item:GetAttachParentActor()
            local amount = item.Value
            if valid(parent) and type(amount) == "number" and amount >= 0 then
                local name = parent:GetFullName()
                local contents = bags[name] or { count = 0, value = 0 }
                contents.count, contents.value = contents.count + 1, contents.value + math.floor(amount)
                bags[name] = contents
            end
        end
    end
    return bags
end

local function publish(rows)
    -- Replace the completed snapshot in the mod directory; the reader retries on its next timer tick.
    local temp = outputFile .. ".tmp"
    local file = io.open(temp, "w")
    if not file then return end
    file:write(table.concat(rows, "\n"), "\n")
    file:close()
    os.remove(outputFile)
    if not os.rename(temp, outputFile) then os.remove(temp) end
end

local function update()
    local controller = FindFirstOf("RobberController_C")
    if not valid(controller) then
        if original then restore() end
        return
    end
    local world = controller:GetWorld()
    if not valid(world) then return end
    local mapPath = world:GetFullName()
    local map = mapPath:match("%.([^%.]+)$") or mapPath
    local pawn = gameplay:GetPlayerCharacter(controller, 0)
    local mode = gameplay:GetGameMode(controller)
    local standalone = sys:IsStandalone(controller) == true
    local inMission = standalone and valid(pawn) and valid(mode) and mode:GetFullName():find("RobberGM", 1, true) ~= nil
    local marker = inMission and (pawn:GetFullName() .. "@" .. tostring(world:GetAddress())) or (mapPath .. "@idle")
    marker = clean(marker)
    if marker ~= session then
        restore()
        session, started = marker, os.time()
    end
    local total = 0
    local rows = {""}
    if inMission then
        updatePractice(pawn)
        if protected then
            local health, maxHealth = pawn.Health, pawn.MaxHealth
            if type(health) == "number" and type(maxHealth) == "number" and health > 0 and health < maxHealth then
                pawn.Health = maxHealth
            end
        end
        local origin = pawn:K2_GetActorLocation()
        local contents = bagContents()
        local seen = {}
        for _, name in ipairs({"Duffelbag_C", "TutorialDuffelbag_C"}) do
            for _, bag in ipairs(FindAllOf(name) or {}) do
                local id = valid(bag) and bag:GetFullName() or ""
                if id ~= "" and not seen[id] and id:find(mapPath:match(" ([^ ]+)$") or mapPath, 1, true) then
                    seen[id] = true
                    local pos = bag:K2_GetActorLocation()
                    local x, y, z = (pos.X-origin.X)/100, (pos.Y-origin.Y)/100, (pos.Z-origin.Z)/100
                    local items = contents[id]
                    local count, value = items and items.count or 0, items and items.value or 0
                    total = total + value
                    rows[#rows+1] = string.format("B\t%s\t%.2f\t%.2f\t%.2f\t%d\t%d", clean(id),
                        x, y, math.sqrt(x*x+y*y+z*z), count, value)
                end
            end
        end
    end
    rows[1] = string.format("HEIST1\t%s\t%s\t%d\t%d\t%g\t%g\t%d\t%d", session, clean(map:gsub("_", " ")),
        inMission and 1 or 0, inMission and math.max(0, os.time()-started) or 0, walk, jump, protected and 1 or 0, total)
    publish(rows)
end

LoopAsync(350, function()
    if pending then return false end
    pending = true
    ExecuteInGameThread(function()
        local ok, err = pcall(update)
        pending = false
        if not ok and err ~= lastError then print("[HeistKit] " .. tostring(err)); lastError = err end
        if ok then lastError = "" end
    end)
    return false
end)
