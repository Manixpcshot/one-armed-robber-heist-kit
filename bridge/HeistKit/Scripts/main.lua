local source = debug.getinfo(1, "S").source:sub(2)
local directory = source:match("^(.*)[/\\][^/\\]+$") or "."
local base = directory .. "/"
local practiceFile = base .. "practice.tsv"
local economyFile = base .. "economy.tsv"
local outputFile = base .. "status.tsv"
local requestFile = base .. "panel-request.txt"
local heartbeatFile = base .. "companion-heartbeat.txt"

local sys = StaticFindObject("/Script/Engine.Default__KismetSystemLibrary")
local gameplay = StaticFindObject("/Script/Engine.Default__GameplayStatics")
local session, lastCommand, acknowledged = "", "", ""
local started = os.time()
local walk, jump, protected = 1, 1, false
local options, wallet = 0, nil
local economy, lastEconomy, economyAck, economyResult = nil, "", "", ""
local menuWorld, menuReadyAt = nil, 0
local lootCache, lootAt = {}, 0
local boosted = {}
local sensors, sensorAt = {}, 0
local weaponState
local original
local pending = false
local lastError = ""
local queuedRequest = false
local requestedAt, requestSequence, launchedAt = 0, 0, 0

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

local function enabled(mask)
    return (options & mask) ~= 0
end

local function restoreSensors()
    for _, entry in pairs(sensors) do
        if valid(entry.object) then
            safe(function()
                if entry.camera then
                    if not entry.object:GetGenerateOverlapEvents() then entry.object:SetGenerateOverlapEvents(entry.overlap) end
                else
                    if entry.sight and not entry.object.bSeePawns then entry.object.bSeePawns = entry.sees end
                    if entry.sight and entry.object.SightRadius == 0 then entry.object.SightRadius = entry.radius end
                    if entry.hearing and not entry.object.bHearNoises then entry.object.bHearNoises = entry.hears end
                end
            end)
        end
    end
    sensors, sensorAt = {}, 0
end

local function scanSensors(worldName)
    if os.time() < sensorAt then return end
    sensorAt = os.time() + 1
    if not (enabled(1) or enabled(2048) or enabled(4096)) then return end
    local function each(class, visit)
        for _, actor in ipairs(FindAllOf(class) or {}) do
            if valid(actor) and actor:GetFullName():find(worldName, 1, true) then safe(function() visit(actor) end) end
        end
    end
    if enabled(1) or enabled(4096) then
        local function guard(actor)
            local sensor = actor.PawnSensing
            if not valid(sensor) then return end
            local id = sensor:GetFullName()
            local entry = sensors[id]
            if not entry then
                entry = {object = sensor, sees = sensor.bSeePawns, radius = sensor.SightRadius, hears = sensor.bHearNoises}
                sensors[id] = entry
            end
            if enabled(1) then
                sensor.bSeePawns, sensor.SightRadius, entry.sight = false, 0, true
            end
            if enabled(4096) then sensor.bHearNoises, entry.hearing = false, true end
        end
        each("NPC_Guard_C", guard)
        each("SensingActor_C", guard)
    end
    if enabled(2048) then
        each("CameraBP_C", function(actor)
            local sensor = actor.CameraViewCollision
            if not valid(sensor) then return end
            local id = sensor:GetFullName()
            if not sensors[id] then
                sensors[id] = {object = sensor, camera = true, overlap = sensor:GetGenerateOverlapEvents()}
            end
            sensor:SetGenerateOverlapEvents(false)
        end)
    end
end

local function restoreWeapon()
    local old = weaponState
    weaponState = nil
    if old and valid(old.gun) then
        local gun = old.gun
        if old.refilled and gun.BulletsLeft == old.capacity then gun.BulletsLeft = old.magazine end
        if old.reduced and gun.RecoilStrength == 0 then gun.RecoilStrength = old.recoil end
    end
end

local function heldWeapon(pawn)
    local gun = pawn.HoldingGun
    if not valid(gun) then gun = pawn.HoldingActor end
    if valid(gun) and type(gun.BulletsLeft) == "number" then return gun end
end

local function updateGear(pawn)
    if not (enabled(1024) or enabled(8192)) then return end
    local gun = heldWeapon(pawn)
    if not gun then
        if weaponState then restoreWeapon() end
        return
    end
    if weaponState and gun:GetAddress() ~= weaponState.gun:GetAddress() then restoreWeapon() end
    if not weaponState then
        local capacity = gun.MagSize
        weaponState = {gun = gun, magazine = gun.BulletsLeft, recoil = gun.RecoilStrength,
            capacity = type(capacity) == "number" and math.max(1, capacity) or math.max(1, gun.BulletsLeft)}
    end
    local state = weaponState
    if enabled(1024) then
        state.capacity = math.max(state.capacity, gun.BulletsLeft)
        if gun.BulletsLeft < state.capacity then gun.BulletsLeft = state.capacity end
        state.refilled = true
    end
    if enabled(8192) and type(state.recoil) == "number" then
        gun.RecoilStrength, state.reduced = 0, true
    end
end

local movementMods = {
    { flag = 32, property = "MaxWalkSpeedCrouched", value = function(base) return base * 3 end },
    { flag = 64, property = "AirControl", value = function(base) return math.max(base, .95) end },
    { flag = 128, property = "BrakingDecelerationWalking", value = function(base) return math.max(base, 8000) end },
    { flag = 512, property = "JumpMaxCount", pawn = true, value = function(base) return math.max(base, 3) end }
}

local function applyMovementMods(saved, reset)
    for _, mod in ipairs(movementMods) do
        local target = mod.pawn and saved.pawn or saved.move
        local current = target[mod.property]
        local entry = saved.mobility[mod.property]
        if type(current) == "number" then
            if not reset and enabled(mod.flag) then
                if not entry or current ~= entry.applied then entry = { base = current } end
                target[mod.property] = mod.value(entry.base)
                entry.applied = target[mod.property]
                saved.mobility[mod.property] = entry
            elseif entry then
                if current == entry.applied then target[mod.property] = entry.base end
                saved.mobility[mod.property] = nil
            end
        end
    end
end

local function restoreLoot()
    for _, entry in pairs(boosted) do
        if valid(entry.item) and entry.item.Value == entry.applied then entry.item.Value = entry.value end
    end
    boosted = {}
end

local function readLine(path)
    local file = io.open(path, "r")
    if not file then return "" end
    local line = file:read("*l") or ""
    file:close()
    return line
end

local function updateWallet(controller)
    local balance = valid(controller) and controller.Cash
    if enabled(2) and type(balance) == "number" then
        if not wallet then wallet = { controller = controller, balance = balance } end
        if balance < 99999999 then controller.Cash = 99999999 end
    elseif wallet then
        if valid(wallet.controller) then wallet.controller.Cash = wallet.balance end
        wallet = nil
    end
end

local function restoreEconomy(controller)
    if not economy then return end
    local old = economy
    economy = nil
    local function restoreFields(target)
        if not valid(target) then return end
        for field, value in pairs(old.original) do target[field] = value end
    end
    safe(function() restoreFields(old.controller) end)
    if valid(controller) and controller:GetAddress() ~= old.address then
        safe(function() restoreFields(controller) end)
    end
end

local function syncEconomy(controller)
    if not economy then return true end
    local address = controller:GetAddress()
    if address ~= economy.address then
        -- Wait for the new controller's profile values to load after world travel.
        if economy.nextAddress ~= address then
            economy.nextAddress, economy.readyAt = address, os.time() + 2
        end
        if os.time() < economy.readyAt then return false end
        for field, value in pairs(economy.current) do
            if type(controller[field]) ~= "number" then return false end
            controller[field] = value
        end
        economy.address, economy.controller = address, controller
    end
    for field in pairs(economy.current) do
        if field ~= "Cash" or not enabled(2) then economy.current[field] = controller[field] end
    end
    return true
end

local function updateEconomy(controller)
    local line = readLine(economyFile)
    if line == "" or line == lastEconomy then return end
    lastEconomy = line
    local marker, nonce, action, input = line:match("^([^\t]+)\t(%d+)\t([a-z]+)\t(%d+)$")
    if marker ~= session then return end
    local amount = tonumber(input)
    local ok, applied = pcall(function()
        if action == "reset" then
            options = options & ~2
            updateWallet(controller)
            restoreEconomy(controller)
            return true
        end
        if not amount or amount > 999999999 then return false end
        local field, value
        if action == "cashadd" or action == "cashset" then
            options = options & ~2
            updateWallet(controller)
            local current = controller.Cash
            if type(current) ~= "number" then return false end
            field, value = "Cash", action == "cashadd" and math.min(999999999, math.max(0, current) + amount) or amount
        elseif action == "levelset" and amount >= 1 and amount <= 1000 and type(controller.Level) == "number" then
            field, value = "Level", amount
        elseif action == "xpset" and amount <= 10000000 and type(controller.EXP) == "number" then
            field, value = "EXP", amount
        else
            return false
        end
        if not economy then
            economy = {controller = controller, address = controller:GetAddress(), original = {}, current = {}}
        end
        if economy.original[field] == nil then economy.original[field] = controller[field] end
        controller[field] = value
        economy.current[field] = controller[field]
        return true
    end)
    economyAck, economyResult = nonce, (ok and applied) and "ok" or "unavailable"
end

local function writeLine(path, line)
    local file = io.open(path, "w")
    if not file then return false end
    local result = file:write(line, "\n")
    file:close()
    return result ~= nil
end

RegisterKeyBind(Key.F5, function() queuedRequest = true end)

local function updateLauncher()
    local now = os.time()
    if queuedRequest then
        queuedRequest = false
        requestSequence = requestSequence + 1
        if writeLine(requestFile, tostring(now) .. ":" .. tostring(requestSequence)) then requestedAt = now end
    end
    if requestedAt == 0 then return end
    local heartbeat = tonumber(readLine(heartbeatFile)) or 0
    if heartbeat >= requestedAt - 2 then
        if heartbeat >= requestedAt then requestedAt = 0 end
        return
    end
    if now - launchedAt < 2 or now - requestedAt > 12 then return end
    launchedAt = now
    local exe = readLine(base .. "companion-path.txt")
    if not exe:lower():match("^%a:[/\\].*[/\\]heistkit%.exe$") or exe:find('[%"%%!&|<>%^\r\n]') then return end
    local file = io.open(exe, "rb")
    if not file then return end
    file:close()
    os.execute('start "" /b "' .. exe .. '" --show --from-game')
end

local function restore()
    if original and valid(original.pawn) and valid(original.move) then
        local saved = original
        safe(function()
            if saved.move.MaxWalkSpeed == saved.walkApplied then saved.move.MaxWalkSpeed = saved.walk end
            if saved.move.JumpZVelocity == saved.jumpApplied then saved.move.JumpZVelocity = saved.jump end
            if saved.pawn.bCanBeDamaged == saved.damageApplied then saved.pawn.bCanBeDamaged = saved.damage end
            if saved.hiddenByKit then saved.pawn:SetActorHiddenInGame(saved.hidden) end
            if saved.move.GravityScale == saved.gravityApplied then saved.move.GravityScale = saved.gravity end
            if saved.pawn.CustomTimeDilation == saved.timeApplied then saved.pawn.CustomTimeDilation = saved.time end
            applyMovementMods(saved, true)
        end)
    end
    original = nil
    walk, jump, protected, options = 1, 1, false, 0
    if wallet then updateWallet(wallet.controller) end
    safe(restoreWeapon)
    restoreSensors()
    restoreLoot()
    lootCache, lootAt = {}, 0
end

local function updatePractice(pawn)
    if not original then
        local movement = pawn.CharacterMovement
        if not valid(movement) then return end
        original = {
            pawn = pawn, move = movement, walk = movement.MaxWalkSpeed,
            jump = movement.JumpZVelocity, damage = pawn.bCanBeDamaged,
            hidden = pawn.bHidden == true, gravity = movement.GravityScale, time = pawn.CustomTimeDilation, mobility = {}
        }
    end
    local command = readLine(practiceFile)
    if command ~= "" then
        if command ~= lastCommand then
            lastCommand = command
            local marker, nonce, nextWalk, nextJump, nextProtection, flags =
                command:match("^([^\t]+)\t(%d+)\t([%d%.]+)\t([%d%.]+)\t([01])\t(%d+)$")
            local w, j = tonumber(nextWalk), tonumber(nextJump)
            local bits = tonumber(flags)
            if marker == session and w and j and bits and bits <= 32767 and w >= 1 and w <= 3 and j >= 1 and j <= 3 then
                local previous = options
                walk, jump, protected, options = w, j, nextProtection == "1", bits
                if ((previous ~ options) & (1 | 2048 | 4096)) ~= 0 then restoreSensors() end
                if ((previous ~ options) & (1024 | 8192)) ~= 0 then safe(restoreWeapon) end
                if enabled(256) then options = options & ~4 end
                acknowledged = nonce
                lootAt = 0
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
    if enabled(1) ~= (original.hiddenByKit == true) then
        pawn:SetActorHiddenInGame(enabled(1) or original.hidden)
        original.hiddenByKit = enabled(1)
    end
    if movement.GravityScale ~= original.gravityApplied then original.gravity = movement.GravityScale end
    if pawn.CustomTimeDilation ~= original.timeApplied then original.time = pawn.CustomTimeDilation end
    local gravity = original.gravity * (enabled(8) and .35 or 1)
    local time = original.time * (enabled(4) and .55 or enabled(256) and 1.6 or 1)
    if movement.GravityScale ~= gravity then movement.GravityScale = gravity end
    if pawn.CustomTimeDilation ~= time then pawn.CustomTimeDilation = time end
    original.gravityApplied, original.timeApplied = movement.GravityScale, pawn.CustomTimeDilation
    original.walkApplied, original.jumpApplied, original.damageApplied =
        movement.MaxWalkSpeed, movement.JumpZVelocity, original.pawn.bCanBeDamaged
    applyMovementMods(original, false)
end

local function classify(controller, mode, pawn, mapPath)
    local state = gameplay:GetGameState(controller)
    local players = valid(state) and safe(function() return #state.PlayerArray end) or 0
    local standalone = sys:IsStandalone(controller) == true
    local game = gameplay:GetGameInstance(controller)
    local lobby = valid(game) and safe(function() return tostring(game.LobbyType:ToString()):lower() end)
    local privacy = lobby and lobby:match("private%s*$")
    local privateHost = privacy and players == 1 and valid(mode)
    if mapPath:find("/Maps/Menu/MainMenu.", 1, true) then
        if valid(pawn) and (standalone or privateHost) then return "menu_private", players end
        if not valid(pawn) or players == 0 or not lobby or lobby == "" then return "loading", players end
        return "menu", players
    end
    if mapPath:find("/Maps/Menu/", 1, true) then return "loading", players end
    if players > 1 then return "locked", players end
    if not valid(mode) or not valid(pawn) or not mode:GetFullName():find("RobberGM", 1, true) then
        return "loading", players
    end
    if standalone then return "solo", players end
    -- GetGameMode is available only on the authority. PlayerArray and LobbyType
    -- keep this limited to the host of a one-player private mission.
    if privateHost then
        return "private", players
    end
    if players == 0 or not lobby or lobby == "" then return "loading", players end
    return "locked", players
end

local function bagContents(worldName)
    local bags = {}
    if not enabled(16) and next(boosted) then restoreLoot() end
    for _, item in ipairs(FindAllOf("Money_base_C") or {}) do
        if valid(item) and item:GetFullName():find(worldName, 1, true) then
            local parent = item:GetAttachParentActor()
            local amount = item.Value
            if enabled(16) and type(amount) == "number" and amount > 0 then
                local key = item:GetFullName()
                if not boosted[key] then
                    local applied = math.min(10000000, math.floor(amount * 5))
                    item.Value = applied
                    boosted[key] = { item = item, value = amount, applied = applied }
                    amount = item.Value
                end
            end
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
    map = map:gsub("_", " "):gsub("(%l)(%u)", "%1 %2")
    local pawn = gameplay:GetPlayerCharacter(controller, 0)
    local mode = gameplay:GetGameMode(controller)
    local state, players = classify(controller, mode, pawn, mapPath)
    local inMission = state == "solo" or state == "private"
    if state == "menu_private" and menuWorld ~= world:GetAddress() then
        menuWorld, menuReadyAt = world:GetAddress(), os.time() + 2
    end
    local economyReady = (inMission or (state == "menu_private" and os.time() >= menuReadyAt)) and syncEconomy(controller)
    if state == "locked" or state == "menu" then restoreEconomy() end
    local worldId = tostring(world:GetAddress())
    local marker = inMission and (pawn:GetFullName() .. "@" .. worldId) or (mapPath .. "@" .. state .. "@" .. worldId)
    marker = clean(marker)
    if marker ~= session then
        restore()
        session, started, acknowledged, economyAck, economyResult = marker, os.time(), "", "", ""
    end
    local total = 0
    local rows = {""}
    if inMission then
        updatePractice(pawn)
        updateWallet(controller)
        safe(function() updateGear(pawn) end)
        scanSensors(mapPath:match(" ([^ ]+)$") or mapPath)
        if protected or enabled(16384) then
            local health, maxHealth = pawn.Health, pawn.MaxHealth
            if type(health) == "number" and type(maxHealth) == "number" and health > 0 and health < maxHealth then
                pawn.Health = maxHealth
            end
        end
        local origin = pawn:K2_GetActorLocation()
        if os.time() >= lootAt then
            lootCache, lootAt = bagContents(mapPath:match(" ([^ ]+)$") or mapPath), os.time() + 1
        end
        local contents = lootCache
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
    if economyReady then updateEconomy(controller) end
    local health, maxHealth = 0, 0
    if inMission then
        health, maxHealth = tonumber(pawn.Health) or 0, tonumber(pawn.MaxHealth) or 0
    end
    local cash = economyReady and tonumber(controller.Cash) or -1
    local gun = inMission and heldWeapon(pawn)
    local rounds = gun and math.floor(gun.BulletsLeft) or -1
    local level = economyReady and tonumber(controller.Level) or -1
    local xp = economyReady and tonumber(controller.EXP) or -1
    rows[1] = string.format("HEIST5\t%s\t%s\t%s\t%d\t%g\t%g\t%d\t%d\t%s\t%d\t%g\t%g\t%d\t%d\t%d\t%d\t%.3f\t%s\t%s", session, clean(map),
        state, inMission and math.max(0, os.time()-started) or 0, walk, jump, protected and 1 or 0, total,
        acknowledged, players, health, maxHealth, options, math.floor(cash or -1), rounds,
        math.floor(level or -1), xp or -1, economyAck, economyResult)
    publish(rows)
end

LoopAsync(350, function()
    updateLauncher()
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
