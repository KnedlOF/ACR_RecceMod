-- ACR Recce, the part inside Assetto Corsa Rally: a Recce tile in the Racing menu and the co-driver's notebook on screen.
-- It talks to ACR Recce.exe through small text files in the folder named in link.txt. No game file is changed.
local U = require("UEHelpers")
local here = debug.getinfo(1, "S").source:gsub("^@", ""):match("^(.*[/\\])") or ""
-- This mod was called AcrRecce before. Both would run at once, so the old one is switched off for good; if it has started already, it has this session
do
    local old = here .. "../../AcrRecce/Scripts/main.lua"; local f = io.open(old, "r")
    if f then
        f:close(); os.rename(old, old .. ".old"); print("[ACR Recce] the old AcrRecce is switched off\n")
        f = io.open(here .. "../../mods.txt", "r"); local t = f and f:read("a") or ""; if f then f:close() end
        if ("\n" .. t):find("\n%s*AcrRecce%s*:%s*1") then return end
    end
end
local link
do local f = io.open(here .. "link.txt", "r"); if f then link = f:read("l"); f:close() end end
if not link then print("[ACR Recce] link.txt is missing: start the game from ACR Recce once\n"); return end
link = link:gsub("[\r\n]+$", "") .. "/"

local FONT = "/Game/Data/UI/Fonts/Rajdhani-Medium_Font.Rajdhani-Medium_Font"
local recce, opened, fresh, hud, id, world_name, road_for, stage_km, beat = false, 0, {}, nil, 0, "", "", 0, 0
local app, app_seq, app_seen = {}, "", 0
local no_app -- what to say while the app is silent, further down

local function log(s) print("[ACR Recce] " .. tostring(s) .. "\n") end
local function ok(o) return o ~= nil and o:IsValid() end
local function try(what, f) local good, e = pcall(f); if not good then log(what .. ": " .. tostring(e)) end; return good end
local function live(class) for _, o in ipairs(FindAllOf(class) or {}) do if ok(o) and not o:GetFullName():find("Default__") then local n = o:GetFullName(); if n:find("Transient") or n:find("PersistentLevel") then return o end end end end
local function write(name, text) local f = io.open(link .. name, "w"); if f then f:write(text); f:close() end end

-- ------------------------------------------------------------------ the menu
local MODES = { Rally = true, TimeAttack = true, FreePractice = true, Recce = true, SearchLobbies = true, CreateLobby = true }
local open_page -- the Pacenotes page, further down
local function chosen(name)
    if name == "Pacenotes" then open_page = true; return end
    if not MODES[name] then return end
    if name ~= "Recce" then if recce then log("mode: " .. name) end; recce = false; return end
    if os.time() - opened < 2 then return end
    opened = os.time(); log("mode: Recce")
    ExecuteInGameThread(function() try("open Recce", function()
        local fsm = live("FSM_MainPCClient_C"); local t = { Type = 1, Value = FName("SetupFreePractice") }
        if fsm and fsm:IsValidTransition(t) then recce = true; fsm:Trigger(t) else log("the menu isn't ready for it") end
    end) end)
end
local function on_click(self) pcall(function() local b = self:get(); if b:IsA("/Script/dmui.UIBaseButton") then chosen(b.ButtonName:ToString()) end end) end
RegisterHook("/Script/CommonUI.CommonButtonBase:HandleButtonClicked", on_click) -- the mouse
-- Enter presses a tile without telling anyone, so the key itself is watched while one of the tiles is highlighted
local enter, escape, tiles = false, false, {}
RegisterKeyBind(Key.RETURN, function() enter = true end)
RegisterKeyBind(Key.ESCAPE, function() escape = true end)
local function on_enter()
    enter = false
    for _, b in ipairs(tiles) do if ok(b) and b:HasFocusedDescendants() then chosen(b.ButtonName:ToString()); return end end
end

local function rest(b) -- how the game draws a tile nobody points at
    local x = b.TextBlock:GetParent()
    while ok(x) and x:GetFName():ToString() ~= "TextBorder" do x = x:GetParent() end
    if ok(x) then x:SetBrushColor({ R = 0.01, G = 0, B = 0.01, A = 0.35 }) end
    b.ButtonImage:SetColorAndOpacity({ R = 1, G = 1, B = 1, A = 1 })
end

local function crop(b, from) -- the pictures are twice as wide as these tiles: show half of one instead of squeezing it. from nil: this one fits
    local im = b.ButtonImage; local uv = im.Brush.UVRegion; uv.Min.X = from or 0; uv.Min.Y = 0; uv.Max.X = from and from + 0.5 or 1; uv.Max.Y = 1; uv.bIsValid = 1; im:SetBrush(im.Brush)
end

-- the game's third tile makes room for ours. Again if the game puts another one there
local function share(l, b, fp, from_old)
    local fp_box = l.UIMenuLayoutBorder3:GetParent(); fp_box:SetWidthOverride(264); fp_box.Slot:SetHorizontalAlignment(1); fp_box.Slot:SetPadding({ Left = 9, Top = 549, Right = 0, Bottom = 0 })
    try("pictures", function() crop(fp, from_old) end)
    local rally, ta = l.UIMenuLayoutBorder1:GetChildAt(0), l.UIMenuLayoutBorder2:GetChildAt(0)
    try("navigation", function() fp:SetNavigationRuleExplicit(1, b); b:SetNavigationRuleExplicit(0, fp); b:SetNavigationRuleExplicit(2, ta) end) -- 0 left, 1 right, 2 up
    for i = #tiles, 1, -1 do if not ok(tiles[i]) or tiles[i]:GetAddress() == b:GetAddress() then table.remove(tiles, i) end end
    for _, x in ipairs({ rally, ta, fp, b }) do tiles[#tiles + 1] = x end; tiles.with = tiles.with or {}; tiles.with[b:GetAddress()] = fp:GetAddress()
end

-- a tile of ours on the third row, sharing it with the one that was there
local function add_tile(l, name, picture, from, from_old)
    local fp_border = l.UIMenuLayoutBorder3; local overlay = fp_border:GetParent():GetParent(); local fp = fp_border:GetChildAt(0); if not ok(overlay) or not ok(fp) then return end; local mine
    for i = overlay:GetChildrenCount() - 1, 0, -1 do
        local good, box, b, n = pcall(function() local box = overlay:GetChildAt(i); local b = box:IsA("/Script/UMG.SizeBox") and box:GetChildAt(0); if b and ok(b) and b:IsA("/Script/dmui.UIBaseButton") then return box, b, b.ButtonName:ToString() end end)
        if good and n == name then mine = b; if box:GetVisibility() == 1 or box:GetVisibility() == 2 then box:SetVisibility(0) end elseif good and (n == "Recce" or n == "Pacenotes") then box:RemoveFromParent() end -- the page was used for the other menu before
    end
    if mine then if not tiles.with or tiles.with[mine:GetAddress()] ~= fp:GetAddress() then share(l, mine, fp, from_old) end; return end -- has it already
    local b = StaticFindObject("/Script/UMG.Default__WidgetBlueprintLibrary"):Create(l, fp:GetClass(), nil) -- owned by this page, like its own tiles
    if not ok(b) then return end
    local box = StaticConstructObject(StaticFindObject("/Script/UMG.SizeBox"), l.WidgetTree)
    local good, e = pcall(function()
        box:SetWidthOverride(264); box:SetHeightOverride(175); box:SetContent(b)
        local s = overlay:AddChildToOverlay(box); s:SetHorizontalAlignment(3); s:SetVerticalAlignment(1); s:SetPadding({ Left = 0, Top = 549, Right = 9, Bottom = 0 })
        b:SetButtonName(FName(name)); b:SetButtonText(FText(name))
        -- one of the game's own pictures. Not with SetButtonImageFromTexture: it wants a file reference and crashes on a picture
        local pic = StaticFindObject("/Game/Data/UITextures/MenuImages/" .. picture); if ok(pic) then b.ButtonImage:SetBrushFromTexture(pic, false) end
        try("pictures", function() crop(b, from) end); share(l, b, fp, from_old)
    end)
    if not good then pcall(function() box:RemoveFromParent() end); error(e, 0) end -- no half a tile
    fresh[#fresh + 1] = { b, 4 }; log(name .. " tile added"); return b
end

local trouble, trouble_at, pages = "", 0, {}
local function menu_step()
    if os.time() - trouble_at >= 2 then for _, l in ipairs(FindAllOf("WB_RaceLayout_C") or {}) do
        local good, third = pcall(function() return ok(l) and l:GetFullName():find("Transient") and l.UIMenuLayoutBorder3:GetChildAt(0).ButtonName:ToString() end)
        if good and third and not pages[third] then pages[third] = true; log("menu page with " .. third) end -- once each: tells what the game calls its tiles if ours is ever missing
        local fine, e = true, nil
        if good and third == "FreePractice" then fine, e = pcall(add_tile, l, "Recce", "MainMenu_Home/T_Wiki.T_Wiki", 0.22, 0.1) end
        if good and third == "CarSelection" then fine, e = pcall(add_tile, l, "Pacenotes", "MainMenu_Profile/T_CrewCustomization.T_CrewCustomization", nil, 0.3) end
        if not fine then trouble_at = os.time(); if trouble ~= tostring(e) then trouble = tostring(e); log("tile: " .. trouble) end end -- one page that fails doesn't stop the others
    end end
    for i = #fresh, 1, -1 do -- a new tile starts out drawn as if chosen
        local t = fresh[i]; t[2] = t[2] - 1
        if t[2] < 0 or not ok(t[1]) then table.remove(fresh, i) elseif not t[1]:IsHovered() and not t[1]:HasKeyboardFocus() then try("tile colours", function() rest(t[1]) end) end
    end
    if recce and os.time() - opened > 4 and not live("FSM_SetupRaceEventClient_C") then recce = false; log("left Recce") end
end

-- the Free Practice pages, under their Recce name
local function rename_pages()
    for _, h in ipairs(FindAllOf("WB_HubTextImage_C") or {}) do pcall(function() if h:GetFullName():find("Transient") and h.TextBlock:GetText():ToString() == "Free Practice" then h.TextBlock:SetText(FText("Recce")) end end) end
    for _, c in ipairs({ "WB_ConfirmationButtonHub_C", "WB_CommonServiceParkButton_C" }) do
        for _, b in ipairs(FindAllOf(c) or {}) do pcall(function() if b:GetFullName():find("Transient") and b.ButtonText:ToString() == "Start Session" then b:SetButtonText(FText("Start Recce")) end end) end
    end
end

-- ------------------------------------------------------------------ the notebook on screen
local PAPER, INK, FAINT = { 0.80, 0.74, 0.58 }, { 0.02, 0.02, 0.03 }, { 0.22, 0.19, 0.14 }
local LEFT, RIGHT, RED, WHITE, DARK, GREY = { 0.01, 0.05, 0.30 }, { 0.42, 0.01, 0.01 }, { 0.72, 0.01, 0.01 }, { 1, 1, 1 }, { 0.01, 0.01, 0.015 }, { 0.55, 0.55, 0.55 }
local AMBER = { 1, 0.32, 0.02 }
local function rgb(c, a) return { R = c[1], G = c[2], B = c[3], A = a or 1 } end
local function make(class, outer) return StaticConstructObject(StaticFindObject("/Script/UMG." .. class), outer) end

-- where the notebook lies: 0 is the left or top edge of the screen, 1 the right or bottom one, so it never hangs out and fits every resolution
local BOOK_W, BOOK_H, spot = 444, 580, nil
local function where_it_lies()
    if spot then return spot end
    local f = io.open(link .. "place.txt", "r"); local line = f and f:read("l") or ""; if f then f:close() end; local x, y, side = line:match("^(%S+) (%S+) (%S+)"); x, y = tonumber(x), tonumber(y)
    if x and y and x >= 0 and x <= 1 and y >= 0 and y <= 1 and side == (app.side or side) then spot = { x, y } elseif app.side == "left" then spot = { 0.039, 0.608 } else spot = { 0.988, 0.278 } end
    return spot
end
local function lay(h) local a = { X = h.spot[1], Y = h.spot[2] }; h.slot:SetAnchors({ Minimum = a, Maximum = a }); h.slot:SetAlignment(a) end

local function build_hud()
    local w = make("UserWidget", U.GetGameInstance()); w.WidgetTree = make("WidgetTree", w); local tree = w.WidgetTree
    local page = make("CanvasPanel", tree); tree.RootWidget = page
    local h = { w = w, text = {}, was = {}, cells = {}, cell_was = {} }; local font = StaticFindObject(FONT)
    local book = make("CanvasPanel", tree); h.slot = page:AddChildToCanvas(book); h.slot:SetSize({ X = BOOK_W, Y = BOOK_H }); h.slot:SetPosition({ X = 0, Y = 0 }); spot = nil; h.spot = where_it_lies(); lay(h)
    local function place(x, y, wide, high, child, ax)
        local s = (ax and page or book):AddChildToCanvas(child); ax = ax or 0
        s:SetAnchors({ Minimum = { X = ax, Y = 0 }, Maximum = { X = ax, Y = 0 } }); s:SetPosition({ X = x, Y = y }); s:SetSize({ X = wide, Y = high }); return child
    end
    local function box(x, y, wide, high, c, a, ax) local b = make("Border", tree); b:SetBrushColor(rgb(c, a)); return place(x, y, wide, high, b, ax) end
    local function text(name, x, y, wide, size, c, just, ax)
        local t = make("TextBlock", tree); if ok(font) then t.Font.FontObject = font end; t.Font.Size = size
        t:SetJustification(just or 0); t:SetColorAndOpacity({ SpecifiedColor = rgb(c), ColorUseRule = 0 }); h.text[name] = t; return place(x, y, wide, size * 2, t, ax)
    end
    local X, Y, A = 22, 26, nil -- inside the notebook
    h.plain = { box(X + 6, Y + 6, 400, 452, DARK, 0.45, A), box(X, Y, 400, 452, PAPER, 0.96, A), box(X, Y, 400, 44, RED, 1, A) }
    text("title", X + 14, Y + 5, 200, 20, WHITE, 0, A); text("pass", X + 186, Y + 5, 200, 20, WHITE, 2, A)
    for i = 1, 7 do
        h.plain[#h.plain + 1] = box(X + 14, Y + 91 + (i - 1) * 46, 372, 1, FAINT, 0.45, A)
        text("km" .. i, X + 14, Y + 60 + (i - 1) * 46, 66, 14, FAINT, 0, A); text("row" .. i, X + 82, Y + 50 + (i - 1) * 46, 308, 23, INK, 0, A)
    end
    h.page = place(0, 0, 444, 504, make("Image", tree), A); h.page:SetVisibility(1) -- the handwritten page the app draws; without it the plain rows show
    text("speed", X + 14, Y + 382, 372, 17, INK, 0, A); text("mic", X + 14, Y + 412, 372, 15, FAINT, 0, A)
    -- the trip meter, like the box in front of a real co-driver
    local tx, ty = X, Y + 466
    h.trip_boxes = { box(tx, ty, 400, 86, { 0.02, 0.02, 0.022 }, 0.96, A), box(tx + 10, ty + 10, 222, 66, { 0.05, 0.012, 0 }, 1, A), box(tx + 242, ty + 10, 148, 34, { 0.05, 0.012, 0 }, 1, A) }
    text("trip_name", tx + 18, ty + 12, 60, 11, AMBER, 0, A); text("trip", tx + 10, ty + 11, 212, 34, AMBER, 2, A)
    text("total", tx + 242, ty + 11, 140, 18, AMBER, 2, A); text("tripkeys", tx + 246, ty + 45, 146, 10, GREY, 0, A)
    for i = 1, 14 do
        local x = (i - 8) * 60; h.cells[i] = box(x, 78, 56, 32, DARK, 0.6, 0.5)
        local g = i <= 7 and i or 15 - i; text("cell" .. i, x, 79, 56, 15, GREY, 1, 0.5); h.text["cell" .. i]:SetText(FText((i <= 7 and "L" or "R") .. (g == 7 and "F" or g)))
    end
    h.bar = box(-420, 114, 836, 36, DARK, 0.6, 0.5); text("say", -420, 117, 836, 17, WHITE, 1, 0.5)
    -- the suggestion, in the game's own pacenote symbols
    h.sug = box(-100, 156, 200, 96, DARK, 0.6, 0.5); h.icons = {}
    for i = 1, 5 do local im = make("Image", tree); h.icons[i] = place(0, 160, 88, 88, im, 0.5); im:SetVisibility(1) end
    text("away", 0, 176, 170, 30, WHITE, 0, 0.5); h.sug:SetVisibility(1); h.side = app.side
    w:AddToViewport(-1); w:SetVisibility(3); return h -- under the game's own menus, and never in the way of the mouse
end

local function put(name, s, c)
    local k = s .. (c and (c[1] .. "," .. c[2] .. "," .. c[3]) or ""); if hud.was[name] == k then return end; hud.was[name] = k
    hud.text[name]:SetText(FText(s)); if c then hud.text[name]:SetColorAndOpacity({ SpecifiedColor = rgb(c), ColorUseRule = 0 }) end
end

-- which of the game's pictures belongs to which word
local SYMBOL = { Tightens = "Details/Tightens", TightensLate = "Details/Tightens", Opens = "Details/Opens", OpensLate = "Details/Opens", OverCrest = "Details/OverCrest", OverJump = "Details/OverJump", OverBigJump = "Details/OverJump",
    Bumps = "Details/Bumps", OverBumps = "Details/Bumps", JumpMaybe = "Details/Maybe", Caution = "Details/Caution", CautionInside = "Details/Caution", CautionOutside = "Details/Caution", IntoDip = "Details/OverDip", Dip = "Details/OverDip", DontCut = "Details/DontCut",
    Bump = "Warnings/BumpsSingle", Jump = "Warnings/Jump", JumpBig = "Warnings/Jump", JumpSmall = "Warnings/Jump", Crest = "Warnings/Crest", BigCrest = "Warnings/Crest", SmallCrest = "Warnings/Crest", FlatCrest = "Warnings/Crest", Finish = "Warnings/Finish", KeepLeft = "Warnings/GoLeft", KeepRight = "Warnings/GoRight" }
for i = 1, 5 do SYMBOL["Tighten" .. i] = "Details/Tightens" .. i end
for side, c in pairs({ Left = "L", Right = "R" }) do
    for i = 1, 6 do SYMBOL[side .. i] = "Directions/" .. i .. c end
    for k, v in pairs({ HP = "Hp" .. c, OpenHP = "Hp" .. c, AcuteHP = "AcuteHp" .. c, Square = "Sq" .. c, Flat = "Fl" .. c, Kink = "Kink" .. side, Chicane = c .. "Chicane" }) do SYMBOL[side .. k] = "Directions/" .. v end
end
local function symbol(word)
    local n = SYMBOL[word]; local d = word:match("^Dist(%d+)$"); if d then n = "Distances/" .. d end; if not n then return nil end
    n = n .. "_" .. ({ Di = d and "Distance" or "Direction", De = "Details", Wa = "Warnings" })[n:sub(1, 2)]; local path = "/Game/Data/Pacenote/UI/" .. n .. "." .. n:match("/(.*)")
    local t = StaticFindObject(path); if not ok(t) then LoadAsset(path); t = StaticFindObject(path) end; return ok(t) and t or nil
end
local function suggestion(line)
    if hud.was.sug == line then return end; hud.was.sug = line
    local words, away = line:match("^(%S+) ?(.*)$"); local pics = {}
    if words then for x in words:gmatch("[^,]+") do local t = #pics < 5 and symbol(x); if t then pics[#pics + 1] = t end end end
    local plain = words == "-" -- a call without a picture: words only
    local wide = #pics * 92 + (away and away ~= "" and math.max(160, #away * 17) or 0) + 12; local x = -wide / 2
    hud.sug:SetVisibility((#pics > 0 or plain) and 3 or 1); if #pics > 0 or plain then hud.sug.Slot:SetPosition({ X = x, Y = 156 }); hud.sug.Slot:SetSize({ X = wide, Y = 96 }) end
    for i = 1, 5 do local im = hud.icons[i]; if pics[i] then im:SetBrushFromTexture(pics[i], false); im.Slot:SetPosition({ X = x + 6 + (i - 1) * 92, Y = 160 }); im:SetVisibility(3) else im:SetVisibility(1) end end
    hud.text.away.Slot:SetPosition({ X = x + 18 + #pics * 92, Y = 176 }); hud.text.away.Slot:SetSize({ X = math.max(170, wide), Y = 60 }); put("away", (#pics > 0 or plain) and away or "")
end

local function show_page()
    local n = tonumber(app.page); if not n or hud.page_no == n then return end; hud.page_no = n
    local t = StaticFindObject("/Script/Engine.Default__KismetRenderingLibrary"):ImportFileAsTexture2D(U.GetWorld(), link .. "page" .. n % 4 .. ".png")
    if ok(t) then hud.page:SetBrushFromTexture(t, false); hud.page:SetVisibility(3); if hud.plain then for _, b in ipairs(hud.plain) do b:SetVisibility(1) end; for i = 1, 7 do hud.text["km" .. i]:SetVisibility(1); hud.text["row" .. i]:SetVisibility(1) end; hud.text.title:SetVisibility(1); hud.text.pass:SetVisibility(1); hud.plain = nil end end
end
local function draw()
    local on = os.time() - app_seen <= 3; if on then try("page", show_page) end
    put("title", "RECCE"); put("pass", on and (app.pass or "") or "")
    for i = 1, 7 do local r = on and app["row" .. i] or ""; local km, side, words = r:match("^(.-)|(.-)|(.*)$"); put("km" .. i, km or ""); put("row" .. i, words or "", side == "L" and LEFT or side == "R" and RIGHT or INK) end
    put("speed", on and (app.speed or "") or "", INK)
    put("mic", on and (app.mic or "") or no_app("Open ACR Recce.exe, it does the listening"), FAINT); suggestion(on and app.sug or ""); local empty = on and (app.say or "") == ""; if hud.empty ~= empty then hud.empty = empty; hud.bar:SetVisibility(empty and 1 or 3) end; put("say", on and (app.say or "") or no_app("ACR Recce isn't running"), on and app.flash == "1" and { 1, 0.75, 0.15 } or WHITE)
    local trip = on and app.trip or ""; put("trip", trip ~= "" and trip .. " m" or ""); put("trip_name", trip ~= "" and "TRIP" or ""); put("total", trip ~= "" and (app.total or "") .. " km" or ""); put("tripkeys", trip ~= "" and (app.tripkeys or ""):gsub("|", "\n") or "")
    if hud.was.trip_on ~= (trip ~= "") then hud.was.trip_on = trip ~= ""; for _, b in ipairs(hud.trip_boxes) do b:SetVisibility(trip ~= "" and 3 or 1) end end
    local g = on and tonumber(app.wheel) or 0; local hot = g < 0 and -g or g > 0 and 15 - g or 0
    for i = 1, 14 do local lit = i == hot; if hud.cell_was[i] ~= lit then hud.cell_was[i] = lit; hud.cells[i]:SetBrushColor(rgb(lit and RED or DARK, lit and 1 or 0.6)); hud.text["cell" .. i]:SetColorAndOpacity({ SpecifiedColor = rgb(lit and WHITE or GREY), ColorUseRule = 0 }) end end
end

-- ------------------------------------------------------------------ on the stage
local G, K = StaticFindObject("/Script/Engine.Default__GameplayStatics"), StaticFindObject("/Script/Engine.Default__KismetSystemLibrary")
local road = {} -- a point every 3 m along the middle of the road, in the game's own centimetres

-- ------------------------------------------------------------------ other people on the road: a recce is driven on open roads
-- The game's own parked cars, moved along the road. They keep to their side, slow for bends, pull over when you meet and stop rather than hit you.
-- name, half length, speed in cm/s, then the wheels: rear and front axle, how far out, how high (the same as its radius)
local KINDS = { { "HatchbackA", 215, 1400, { -141, 129, 88.5, 33.5 } }, { "SedanB", 235, 1450, { -126, 144, 88.5, 33.5 } }, { "SuvA", 235, 1350, { -154, 152, 98.5, 42 } }, { "StationWagonA", 235, 1400, { -126, 144, 88.5, 33.5 } },
    { "MpvA", 235, 1300, { -165, 144, 91.5, 33.5 } }, { "VanA", 290, 1200, { -176, 194, 98.5, 38 } }, { "HatchbackA", 215, 1500, { -141, 129, 88.5, 33.5 } } }
local RIMS = { "OZRim14", "OZRim00" }
local cars, me, last_time, jam = {}, nil, 0, false
local function point(s) local i = s / 300 + 1; if i < 1 then i = 1 elseif i > #road - 0.01 then i = #road - 0.01 end; local a, b, t = road[i // 1], road[i // 1 + 1], i % 1; return a[1] + (b[1] - a[1]) * t, a[2] + (b[2] - a[2]) * t, a[3] + (b[3] - a[3]) * t end
local function heading(s, reach) local x1, y1, z1 = point(s - reach); local x2, y2, z2 = point(s + reach); return math.atan(y2 - y1, x2 - x1), math.atan(z2 - z1, math.sqrt((x2 - x1) ^ 2 + (y2 - y1) ^ 2)) end
local function no_cars() for _, c in ipairs(cars) do pcall(function() if ok(c.actor) then c.actor:K2_DestroyActor() end end) end; cars = {}; me = nil end

local function where_am_i(dt)
    local pawn = U.GetPlayerController().Pawn; if not ok(pawn) then return false end; local l = pawn:K2_GetActorLocation(); local from, to = 1, #road
    if me then local i = me.s // 300 + 1; from, to = math.max(1, i - 8), math.min(#road, i + 8) end
    local best, at = 1e18, 1; for i = from, to do local q = road[i]; local d = (q[1] - l.X) ^ 2 + (q[2] - l.Y) ^ 2 + (q[3] - l.Z) ^ 2; if d < best then best = d; at = i end end
    if best > 4000 ^ 2 then if me then me = nil; return where_am_i(dt) end; return false end
    local yaw = heading((at - 1) * 300, 300); local q = road[at]; local s = (at - 1) * 300 + (l.X - q[1]) * math.cos(yaw) + (l.Y - q[2]) * math.sin(yaw)
    local side = -(l.X - q[1]) * math.sin(yaw) + (l.Y - q[2]) * math.cos(yaw)
    if not me then local f = pawn:GetActorForwardVector(); -- the game builds its cars sideways: they drive to the right of their "forward"
        me = { dir = f.X * math.sin(yaw) - f.Y * math.cos(yaw) >= 0 and 1 or -1, start = s, new = true } elseif math.abs(s - me.s) > 5000 then me = nil; return where_am_i(dt) end
    local v = pawn:GetVelocityCMS(); me.jolt = me.vx and math.sqrt((v.X - me.vx) ^ 2 + (v.Y - me.vy) ^ 2) or 0; me.ox, me.oy = me.vx or v.X, me.vy or v.Y; me.vx, me.vy = v.X, v.Y
    me.s = s; me.side = side; me.x, me.y, me.z = l.X, l.Y, l.Z; return true
end

-- For the replay only: a car sent further up the road drives on there, on paper, till it is out of sight; and a new one comes from out of sight
local tape, tails, leads, FAR = { t = {}, f = {}, s = {} }, {}, {}, 40000
local function pose_at(s, dir, off, lift) -- where a car stands on the road
    local hand = dir * (world_name:find("Hafren") and -1 or 1); local function wheels(q) local x, y, z = point(q); local a = heading(q, 350); return x - math.sin(a) * off * hand, y + math.cos(a) * off * hand, z end
    local x1, y1, z1 = wheels(s + dir * 135); local x2, y2, z2 = wheels(s - dir * 135); return (x1 + x2) / 2, (y1 + y2) / 2, (z1 + z2) / 2 + lift, math.deg(math.atan(z1 - z2, 270)), math.deg(math.atan(y1 - y2, x1 - x2))
end
local function free_id(c) -- a replay number no one is using, for the same kind of car with the same rims
    for n = c.n, 255, #RIMS do local used = false; for _, o in ipairs(cars) do if o ~= c and o.k == c.k and o.rid == n then used = true end end; for _, o in ipairs(tails) do if o.k == c.k and o.rid == n then used = true end end; if not used then return n end end; return c.n
end
local function leave(c) if #tape.t == 0 or not c.pose or not me or math.abs(c.s - me.s) > FAR then return end
    tails[#tails + 1] = { k = c.k, rid = c.rid, kind = c.kind, actor = c.actor, s = c.s, dir = c.dir, v = c.v, off = c.off, lift = (c.up[1] + c.up[2]) / 2, steer = 0, age = 0, want = jam and 720 or c.kind[3] * 0.8 }; c.rid = free_id(c)
end
local function arrive(c) if #tape.t > 0 and me then leads[#leads + 1] = { tape = tape, at = #tape.t, t = tape.t[#tape.t], s = c.s, dir = c.dir, v = c.v, off = c.off, rid = c.rid, k = c.k, me = me.s } end end

local function unshape(c) if c.shape then local o = c.shape; c.shape = nil; pcall(function() if ok(o) then o:K2_DestroyComponent(o) end end) end end
-- a traffic jam: slow groups of cars both ways, with open road between them. Whoever is left behind joins again further on
local function join_jam(c, near)
    if c.on and not near then leave(c) end
    local own = 0; for _, o in ipairs(cars) do if o ~= c and o.on then own = own + (o.dir == me.dir and 1 or -1) end end
    if not c.jam then c.jam = true; c.dir = own <= 0 and me.dir or -me.dir end
    local far; for _, o in ipairs(cars) do if o ~= c and o.on and o.dir == c.dir then local rel = (o.s - me.s) * me.dir; if rel > 3000 and (not far or rel > far.rel) then far = { rel = rel, half = o.kind[2], group = o.group } end end end
    local rel, group; c.on = false
    if far and far.group.n < far.group.size and (near or far.rel > 15000) then group = far.group; rel = far.rel + far.half + c.kind[2] + math.random(350, 700)
    else
        group = { n = 0, size = math.random(3, 5), v = math.random(600, 850) }
        if not far then rel = near and (c.dir == me.dir and math.random(5000, 7000) or math.random(9000, 13000)) or math.random(16000, 24000) elseif far.rel < 45000 then rel = math.max(16000, far.rel + math.random(11000, 19000))
        else rel = math.random(16000, 24000); for _, o in ipairs(cars) do if o ~= c and o.on and o.dir == c.dir and math.abs((o.s - me.s) * me.dir - rel) < 9000 then return end end end
    end
    local s = me.s + me.dir * rel; if s < 1500 or s > (#road - 1) * 300 - 1500 or (stage_km > 0 and (s - me.start) * me.dir > stage_km * 100000 - 10000) then return end
    group.n = group.n + 1; c.group = group; c.s = s; c.v = group.v; c.off = 95 + math.random(-10, 10); c.back = c.off; c.acc = 0; c.yaw = nil; c.lean = nil; c.up = { 0, 0, 0 }; c.goal = nil; c.wait = nil; c.slide = nil; c.still = nil; c.behind = 0; unshape(c); c.on = true; c.pose = nil; arrive(c)
end
local function place_car(c, near)
    if jam then join_jam(c, near); return end
    if c.on and not near then leave(c) end
    local rel = near and math.random(15000, 60000) or math.random(42000, 75000); local s = me.s + me.dir * rel
    local far = (s - me.start) * me.dir; c.on = false
    if s < 2000 or s > (#road - 1) * 300 - 2000 or far < 12000 or (stage_km > 0 and far > stage_km * 100000 - 15000) then return end
    for _, o in ipairs(cars) do if o ~= c and o.on and math.abs(o.s - s) < 6000 then return end end
    c.s = s; c.dir = math.random() < 0.65 and -me.dir or me.dir; c.v = c.kind[3] * 0.8; c.off = 95; c.back = 95; c.acc = 0; c.yaw = nil; c.lean = nil; c.up = { 0, 0, 0 }; c.wait = nil; c.slide = nil; unshape(c); c.on = true; c.pose = nil; arrive(c)
end

local function ground(c, x, y, z)
    local hit = {}; if not K:LineTraceSingle(U.GetWorld(), { X = x, Y = y, Z = z + 150 }, { X = x, Y = y, Z = z - 150 }, 0, true, { c.actor }, 0, hit, true, { R = 0, G = 0, B = 0, A = 0 }, { R = 0, G = 0, B = 0, A = 0 }, 0) then return nil end
    local h = hit.ImpactPoint.Z - z; return math.abs(h) < 70 and h or nil -- not the roof of something standing there
end

-- the cars are one solid piece, wheels and all, and those can't be taken off: a slightly bigger tyre and rim go over each one, and those turn
local function part(kind, name) local path = "/Game/VehiclesShared/" .. kind .. "/" .. name .. "/SM_" .. name .. ".SM_" .. name; local m = StaticFindObject(path); if not ok(m) then LoadAsset(path); m = StaticFindObject(path) end; return m end
local function add_wheels(c)
    c.wheels = {}; local q = c.kind[4]; if not q then return end
    local class, big, face = StaticFindObject("/Script/Engine.StaticMeshComponent"), q[4] * 1.025, q[3] + 4.5
    for _, mesh in ipairs({ part("Rims", RIMS[c.n % #RIMS + 1]), part("Tires", "MichelinS03") }) do if ok(mesh) then
        local rim = #c.wheels == 0; local b = mesh:GetBoundingBox().Max; local size = (rim and big * 0.665 or big) / b.Z; local wide = rim and 0.45 or 10 / b.X
        for _, x in ipairs({ q[1], q[2] }) do for _, side in ipairs({ -1, 1 }) do
            local m = c.actor:AddComponentByClass(class, false, { Translation = { X = 0, Y = 0, Z = 0 }, Rotation = { X = 0, Y = 0, Z = 0, W = 1 }, Scale3D = { X = 1, Y = 1, Z = 1 } }, false); if not ok(m) then return end
            m:SetMobility(2); m:SetCollisionEnabled(0); m:SetStaticMesh(mesh); m:SetRelativeScale3D({ X = wide, Y = size, Z = size })
            m:K2_SetRelativeLocationAndRotation({ X = x, Y = side * (face - b.X * wide - (rim and 0.5 or 0)), Z = q[4] }, { Pitch = 0, Yaw = 90 * side, Roll = 0 }, false, {}, true); c.wheels[#c.wheels + 1] = { m, side, x > 0 }
        end end
    end end
end

local function limit(v, most) return math.max(-most, math.min(most, v)) end
-- The game's physics only knows shapes made for it, and a shape stays where it was made. So near you a car gets a new, invisible one each time it has moved.
local SHAPE = "/Script/dmphysics.ObjectMeshColliderComponent"
local function shape(c, x, y, z)
    local dx, dy = x - me.x, y - me.y; if dx * dx + dy * dy > (jam and 1000 or 1500) ^ 2 then unshape(c); return end
    if c.shape and math.abs(x - c.sx) + math.abs(y - c.sy) + math.abs(z - c.sz) < 3 then return end
    unshape(c); local t = { Translation = { X = 0, Y = 0, Z = 0 }, Rotation = { X = 0, Y = 0, Z = 0, W = 1 }, Scale3D = { X = 1, Y = 1, Z = 1 } }
    local m = c.actor:AddComponentByClass(StaticFindObject(SHAPE), false, t, true); if not ok(m) then return end
    m:SetMobility(2); m:SetStaticMesh(c.actor.RootComponent.StaticMesh); m.DynamicObjectMass = 1500; m:SetVisibility(false, false); c.actor:FinishAddComponent(m, false, t); c.shape = m; c.sx, c.sy, c.sz = x, y, z
end
-- hit: you were stopped short with this car right beside you. It is shoved along a bit and stays there for a while
local function crash(c, x, y, yaw)
    if me.jolt < 120 or (c.wait or 0) > 4.5 then return end; local dx, dy = me.x - x, me.y - y; local long, wide = dx * math.cos(yaw) + dy * math.sin(yaw), -dx * math.sin(yaw) + dy * math.cos(yaw)
    if math.abs(long) > c.kind[2] + 260 or math.abs(wide) > 240 then return end
    local road_yaw = heading(c.s, 300); local along = me.ox * math.cos(road_yaw) + me.oy * math.sin(road_yaw); c.slide = limit(along * 0.35, 500); c.v = 0; c.acc = -300; c.wait = 6; log("crash with " .. c.kind[1])
end

local function turn_wheels(c) for _, m in ipairs(c.wheels) do m[1]:K2_SetRelativeRotation({ Pitch = 0, Yaw = 90 * m[2] + (m[3] and c.steer or 0), Roll = -m[2] * c.spin }, false, {}, true) end end

local function drive_car(c, dt, frame)
    local gap = (me.s - c.s) * c.dir; local meeting = c.dir ~= me.dir; local want, pull = c.kind[3], false
    for _, d in ipairs({ 1200, 3000 }) do local a = heading(c.s + c.dir * d, 500) - heading(c.s + c.dir * (d - 1000), 500); a = math.abs((a + math.pi) % (2 * math.pi) - math.pi); if a > 0.01 then want = math.min(want, math.sqrt(300 * 1000 / a)) end end
    if jam then
        want = math.min(want, c.group.v * (0.9 + 0.2 * math.sin(last_time * 0.3 + c.n)))
        if meeting then if gap > -1100 and gap < 5000 then pull = true; want = math.min(want, 450) end
        else -- hang on behind one for a few seconds and it lets you by
            if gap > -2600 and gap < 1100 then c.behind = c.behind + dt elseif gap < -5000 or gap > 1500 then c.behind = 0 end
            if c.behind > 5 or (math.abs(gap) < 550 and gap > -400) then pull = true; want = math.min(want, 380) end
        end
    elseif meeting and gap > -600 and gap < 9000 then pull = true; want = math.min(want, 550) elseif not meeting and gap <= 0 and gap > -3500 then pull = true; want = math.min(want, gap > -1800 and 300 or 700) end
    local lane = c.off * c.dir * (world_name:find("Hafren") and -1 or 1); local room = c.kind[2] + 330
    if gap > 0 and gap < 7000 and (not meeting or math.abs(lane - me.side) < 185) then want = math.min(want, math.max(0, (gap - room - (meeting and 500 or 200)) * 0.6)) end
    for _, o in ipairs(cars) do if o ~= c and o.on and o.dir == c.dir then local g = (o.s - c.s) * c.dir; if g > 0 and g < 4000 then want = math.min(want, math.max(0, (g - (jam and c.kind[2] + o.kind[2] + 250 or 900)) * 0.6)) end end end
    if c.wait then c.wait = c.wait - dt; want = 0; if c.wait <= 0 then c.wait = nil end end
    if c.slide then c.s = c.s + c.slide * dt; c.slide = c.slide - limit(c.slide, 700 * dt); if c.slide == 0 then c.slide = nil end end
    -- the foot moves smoothly from one pedal to the other
    local push = math.max(-600, math.min(180, (want - c.v) * 2)); c.acc = (c.acc or 0) + limit(push - (c.acc or 0), 1500 * dt); c.v = c.v + c.acc * dt; if c.v < 1 then c.v = 0; if c.acc < 0 then c.acc = 0 end end; c.s = c.s + c.dir * c.v * dt
    local goal = pull and (c.kind[4] and c.kind[4][3] > 95 and 215 or 192) + (jam and 14 or 0) or 95; local turn = 90 * dt * (jam and math.max(pull and 0.4 or 0, math.min(1, c.v / 90)) or math.min(1, c.v / 250)); c.off = c.off + limit(goal - c.off, turn)
    if jam and c.v == 0 and c.still and math.abs(goal - c.off) < 15 then crash(c, c.still[1], c.still[2], c.still[3]); shape(c, c.still[1], c.still[2], c.still[4]); if (c.s - me.s) * me.dir > -7000 then return end end -- standing still costs nothing
    -- the front wheels lead, the back ones follow: that is what makes a car look steered
    c.back = c.back or c.off; c.back = c.back + (c.off - c.back) * math.min(1, math.max(c.v, jam and 80 or 0) * dt / 260)
    local hand = c.dir * (world_name:find("Hafren") and -1 or 1); local function wheels(s, off) local x, y, z = point(s); local a = heading(s, 350); return x - math.sin(a) * off * hand, y + math.cos(a) * off * hand, z end
    local x1, y1, z1 = wheels(c.s + c.dir * 135, c.off); local x2, y2, z2 = wheels(c.s - c.dir * 135, c.back)
    local x, y, z = (x1 + x2) / 2, (y1 + y2) / 2, (z1 + z2) / 2; local yaw, pitch = math.atan(y1 - y2, x1 - x2), math.atan(z1 - z2, 270)
    local fx, fy = math.cos(yaw), math.sin(yaw)
    -- leaning out of the bend, nose down under braking, on soft springs
    local swing = c.yaw and ((yaw - c.yaw + math.pi) % (2 * math.pi) - math.pi) / dt or 0; c.yaw = yaw; c.lean = c.lean or { 0, 0, 0, 0 }; local h = c.lean
    local a, b = limit(-c.v * swing / 980 * 0.09, 0.028), limit(c.acc / 980 * 0.05, 0.018); h[2] = h[2] + ((a - h[1]) * 60 - h[2] * 9) * dt; h[1] = h[1] + h[2] * dt; h[4] = h[4] + ((b - h[3]) * 60 - h[4] * 9) * dt; h[3] = h[3] + h[4] * dt
    if (frame + c.n) % 6 == 0 and math.abs(gap) < 25000 then
        local slope = math.tan(pitch); local a, b = ground(c, x + fx * 130, y + fy * 130, z + slope * 130), ground(c, x - fx * 130, y - fy * 130, z - slope * 130); local l, r = ground(c, x + fy * 75, y - fx * 75, z), ground(c, x - fy * 75, y + fx * 75, z)
        c.goal = { a or c.up[1], b or c.up[2], (l and r) and math.max(-0.08, math.min(0.08, math.atan(l - r, 150))) or 0 }
    end
    if c.goal then for i = 1, 3 do c.up[i] = c.up[i] + (c.goal[i] - c.up[i]) * math.min(1, dt * 8) end end
    pitch = pitch + math.atan(c.up[1] - c.up[2], 260)
    c.actor:K2_SetActorLocationAndRotation({ X = x, Y = y, Z = z + (c.up[1] + c.up[2]) / 2 }, { Pitch = math.deg(pitch + h[3]), Yaw = math.deg(yaw), Roll = math.deg(c.up[3] + h[1]) }, false, {}, true)
    c.pose = { x, y, z + (c.up[1] + c.up[2]) / 2, math.deg(pitch + h[3]), math.deg(yaw), math.deg(c.up[3] + h[1]), c.steer or 0 }
    crash(c, x, y, yaw); shape(c, x, y, z + (c.up[1] + c.up[2]) / 2); c.still = c.goal and math.abs(h[1] - a) < 0.004 and math.abs(h[3] - b) < 0.004 and { x, y, yaw, z + (c.up[1] + c.up[2]) / 2 } or nil
    if #c.wheels > 0 and c.v > 0 then
        c.spin = ((c.spin or 0) + math.deg(c.v * dt / c.kind[4][4])) % 360; c.steer = (c.steer or 0) + (limit(math.deg(swing * 270 / math.max(c.v, 100)), 7) - (c.steer or 0)) * math.min(1, dt * 6)
        if math.abs(gap) < 12000 then turn_wheels(c) end
    end
    local rel = (c.s - me.s) * me.dir; if rel < (jam and -7000 or -12000) or rel > 85000 or c.s < 1000 or c.s > (#road - 1) * 300 - 1000 then place_car(c) end
end

local function new_car(k, n)
    local kind = KINDS[k]; local path = "/Game/Props/NonDrivableVehicles/Blueprints/BC_" .. kind[1] .. ".BC_" .. kind[1] .. "_C"; local class = StaticFindObject(path); if not ok(class) then LoadAsset(path); class = StaticFindObject(path) end; if not ok(class) then return end
    local l = U.GetPlayerController().Pawn:K2_GetActorLocation(); local a = U.GetWorld():SpawnActor(class, { X = l.X, Y = l.Y, Z = l.Z - 20000 }, { Pitch = 0, Yaw = 0, Roll = 0 }); if not ok(a) then return end
    a.RootComponent:SetMobility(2); local c = { actor = a, kind = kind, k = k, n = n, rid = n, up = { 0, 0, 0 }, s = 0, wheels = {} }; try("wheels", function() add_wheels(c) end); return c
end

-- ------------------------------------------------------------------ replays
-- The game's replay only knows the game's own things. So where the other cars were is kept here, ten times a second on the replay's own clock, and shown again when it plays
local ghosts, player, playing = {}, nil, false
local POSE = "<BBfffffffbf" -- which car, x y z pitch yaw roll, steering, its way along the road and how far along
local function drive_tails(dt)
    for i = #tails, 1, -1 do local c = tails[i]; local want = c.want; c.age = c.age + 1
        for _, d in ipairs({ 1200, 3000 }) do local a = heading(c.s + c.dir * d, 500) - heading(c.s + c.dir * (d - 1000), 500); a = math.abs((a + math.pi) % (2 * math.pi) - math.pi); if a > 0.01 then want = math.min(want, math.sqrt(300 * 1000 / a)) end end
        for _, l in ipairs({ cars, tails }) do for _, o in ipairs(l) do if o ~= c and o.dir == c.dir and (o.on or l == tails) then local g = (o.s - c.s) * c.dir; if g > 0 and g < 4000 then want = math.min(want, math.max(0, (g - c.kind[2] - o.kind[2] - 250) * 0.6)) end end end end
        c.v = math.max(0, c.v + limit(want - c.v, (want > c.v and 160 or 600) * dt)); c.s = c.s + c.dir * c.v * dt; c.off = c.off + limit(95 - c.off, 90 * dt * math.min(1, c.v / 250))
        if math.abs(c.s - me.s) > FAR or c.age > 900 or c.s < 1000 or c.s > (#road - 1) * 300 - 1000 then table.remove(tails, i)
        else local x, y, z, p, w = pose_at(c.s, c.dir, c.off, 0); if c.age % 3 == 0 and ok(c.actor) then local h = ground(c, x, y, z); if h then c.to = h end end; c.lift = c.lift + ((c.to or c.lift) - c.lift) * 0.3; c.pose = { x, y, z + c.lift, p, w, 0, 0 } end
    end
end
-- a new car's way to where it was put, written into the moments before, a few at a time
local function fill_leads()
    local l = leads[1]; if not l then return end; if l.tape ~= tape then table.remove(leads, 1); return end
    for _ = 1, 8 do
        local i = l.at; local mine = tape.s[i]; if mine == 0 then mine = l.me end; if i < 1 or not mine or math.abs(mine - l.me) > 1500 then table.remove(leads, 1); return end
        l.s = l.s - l.dir * l.v * math.max(0, l.t - tape.t[i]); l.t = tape.t[i]; l.me = mine; local at, f = 1, tape.f[i]
        while at < #f do local _, _, _, _, _, _, _, _, _, dir, s, nx = string.unpack(POSE, f, at); at = nx; if dir == l.dir then local g = (s - l.s) * dir; if g > -750 and g < 750 then l.s = s - dir * 750 end end end -- not through one that was there
        if math.abs(l.s - mine) > FAR or i > 20 and (l.s - mine) * (me and me.dir or 1) < 6000 or l.s < 1000 or l.s > (#road - 1) * 300 - 1000 then table.remove(leads, 1); return end
        local x, y, z, p, w = pose_at(l.s, l.dir, l.off, 0); tape.f[i] = f .. string.pack(POSE, l.rid, l.k, x, y, z, p, w, 0, 0, l.dir, l.s); l.at = i - 1
    end
end
local function clock() if not ok(player) then player = live("BC_ReplayManager_C") end; return player end
local function record()
    local m = clock(); if not m then return end; fill_leads(); local now, last = m:GetTime(), tape.t[#tape.t]
    if last and now < last - 0.5 then
        if now < 5 then tape = { t = {}, f = {}, s = {} }; tails = {}; leads = {} -- a restart
        else local cut, t, f, q = last - now, {}, {}, {}; for i, v in ipairs(tape.t) do if v >= cut then t[#t + 1] = v - cut; f[#f + 1] = tape.f[i]; q[#q + 1] = tape.s[i] end end; tape = { t = t, f = f, s = q } end -- a long drive: the game threw its oldest part away
    elseif last and now - last < 0.1 then return end
    last = tape.t[#tape.t]; if me and #road > 0 and last then drive_tails(math.min(0.5, now - last)) end
    local p = {}; for _, l in ipairs({ cars, tails }) do for _, c in ipairs(l) do if c.pose and (c.on or l == tails) then p[#p + 1] = string.pack(POSE, c.rid, c.k, c.pose[1], c.pose[2], c.pose[3], c.pose[4], c.pose[5], c.pose[6], c.pose[7], c.dir, c.s) end end end
    tape.s[#tape.t + 1] = me and me.s or 0; tape.t[#tape.t + 1] = now; tape.f[#tape.f + 1] = table.concat(p)
end
local function poses(i) local r, f, at = {}, tape.f[i], 1; while at < #f do local n, k, x, y, z, p, w, o, e, _; n, k, x, y, z, p, w, o, e, _, _, at = string.unpack(POSE, f, at); r[n * 16 + k] = { x, y, z, p, w, o, e } end; return r end
local function below(c) if not c.low then c.low = true; local l = U.GetPlayerController().Pawn:K2_GetActorLocation(); c.actor:K2_SetActorLocation({ X = l.X, Y = l.Y, Z = l.Z - 20000 }, false, {}, true) end end
local function stop_tape()
    playing = false; for _, c in pairs(ghosts) do if not c.own and ok(c.actor) then c.actor:K2_DestroyActor() end end; ghosts = {}
    for _, c in ipairs(cars) do c.still = nil; c.hidden = nil; c.low = nil; c.px = nil end
end
local function play_tape(frame)
    if not playing then playing = true; ghosts = {}; tape.at = nil; for _, c in ipairs(cars) do unshape(c); c.own = true; ghosts[c.n * 16 + c.k] = c end; log("replay: " .. #tape.t .. " moments of traffic") end
    local t, now = tape.t, player:GetTime(); local lo, hi = 1, #t; if hi < 2 then return end
    while hi - lo > 1 do local mid = (lo + hi) // 2; if t[mid] <= now then lo = mid else hi = mid end end
    if tape.at ~= lo then tape.at = lo; tape.a = poses(lo); tape.b = poses(lo + 1) end
    local pawn = U.GetPlayerController().Pawn; local eye = ok(pawn) and pawn:K2_GetActorLocation()
    local part = math.max(0, math.min(1, (now - t[lo]) / math.max(0.001, t[lo + 1] - t[lo]))); local made = false
    for id, a in pairs(tape.a) do
        local c = ghosts[id]; if not c and not made and frame % 3 == 0 then made = true; c = new_car(id % 16, id // 16); ghosts[id] = c end
        if c and ok(c.actor) then
            local b = tape.b[id]; if not b or math.abs(a[1] - b[1]) + math.abs(a[2] - b[2]) > 600 then b = a end -- it had been sent further on
            local x, y, z = a[1] + (b[1] - a[1]) * part, a[2] + (b[2] - a[2]) * part, a[3] + (b[3] - a[3]) * part; local yaw = a[5] + ((b[5] - a[5] + 180) % 360 - 180) * part
            c.actor:K2_SetActorLocationAndRotation({ X = x, Y = y, Z = z }, { Pitch = a[4] + (b[4] - a[4]) * part, Yaw = yaw, Roll = a[6] + (b[6] - a[6]) * part }, false, {}, true); c.low = nil
            local way = c.px and (x - c.px) * math.cos(math.rad(yaw)) + (y - c.py) * math.sin(math.rad(yaw)) or 0; c.px, c.py = x, y
            if #c.wheels > 0 and way ~= 0 and math.abs(way) < 500 then c.spin = ((c.spin or 0) + math.deg(way / c.kind[4][4])) % 360; c.steer = a[7]; if not eye or math.abs(eye.X - x) + math.abs(eye.Y - y) < 15000 then turn_wheels(c) end end
        end
    end
    for id, c in pairs(ghosts) do if not tape.a[id] and ok(c.actor) then below(c) end end
end

local function traffic(count, frame)
    if count == 0 or #road < 100 then if #cars > 0 then no_cars() end; return end
    local w = U.GetWorld(); local now = G:GetTimeSeconds(w); local dt = now - last_time; last_time = now; if dt <= 0 then return end; if dt > 0.1 then dt = 0.1 end
    local want_jam = app.jam == "1"; if want_jam ~= jam or #cars > count then jam = want_jam; no_cars() end
    if not where_am_i(dt) then return end
    if me.new then me.new = nil; for _, c in ipairs(cars) do place_car(c, true) end end -- the start, or put back there
    if #cars < count then
        if frame % (jam and 8 or 15) == 0 then -- one at a time, so the picture never stops
        local c = new_car(#cars < 7 and #cars + 1 or math.random(#KINDS), #cars); if not c then return end; cars[#cars + 1] = c; place_car(c, true)
        end
    end
    for _, c in ipairs(cars) do if not ok(c.actor) then no_cars(); return end
        if c.on then c.hidden = false; drive_car(c, dt, frame) elseif frame % 40 == c.n then place_car(c) end
        if not c.on and not c.hidden then c.hidden = true; unshape(c); local x, y, z = point(me.s); c.actor:K2_SetActorLocation({ X = x, Y = y, Z = z - 20000 }, false, {}, true) end
    end
end

local function write_road(world)
    local a = live("SplinesActor"); if not a then return end; local s = a.CenterSpline; local len = s:GetSplineLength(); local t = {}; road = {}
    for d = 0, len, 300 do local p = s:GetLocationAtDistanceAlongSpline(d, 1); road[#road + 1] = { p.X, p.Y, p.Z }; t[#t + 1] = string.format("%.2f %.2f %.2f %.2f", d / 100, p.X / 100, p.Z / 100, p.Y / 100) end
    write("road.txt", table.concat(t, "\n") .. "\nend\n"); road_for = world; log("road written: " .. #t .. " points")
end

-- a recce has no start procedure: end the game's, and the red circle, the stop at the line and the countdown are gone. A restart brings it back, so look every time
local function no_start() local m = live("PlayerStartSequenceManager"); if m and m:IsInProgress() then m:AbortSequence(); log("start procedure skipped") end end
-- no time penalties either: the game keeps its rules in a list on the player, made anew for each session
local function no_penalties() local p = live("PlayerRacePenaltyComponent"); if p and #p.RacePenaltyPolicies > 0 then p.RacePenaltyPolicies:Empty(); p:ServerResetRacePenaltyPlayerData(); log("penalties off") end end
-- people are only a picture with a trigger around it that puts the car back on the road; some stand behind a second trigger along the road's edge.
-- Both go. More people are loaded as the car gets closer, so this is repeated. The game still fetches a car that is far away or far below
local function through_people()
    for _, o in ipairs(FindAllOf("RespawnPlanes") or {}) do if ok(o) and o:GetFullName():find("PersistentLevel") and o:GetActorEnableCollision() then o:SetActorEnableCollision(false); log("road edge off") end end
    local n = 0; for _, b in ipairs(FindAllOf("CrowdCharacterRespawnBoxComponent") or {}) do if ok(b) and b:GetCollisionEnabled() ~= 0 and b:GetFullName():find("PersistentLevel") then b:SetCollisionEnabled(0); n = n + 1 end end
    if n > 0 then log("people to drive through: " .. n) end
end
-- The game's race clock never starts in Recce, so its timer stands still and so does the bar on top. The timer goes, and the bar is moved from here, by where the car is on the road
local top = {}
local function show_timer(on) if top.timer and ok(top.timer) then top.timer:SetVisibility(on and 4 or 1) end; if on then top.timer = nil end end
local function no_timer()
    if top.timer and ok(top.timer) then return end; local w = live("WB_RaceInfo_C"); if not w then return end; local box = w.SessionTimer_HB; if ok(box) then top.timer = box; show_timer(false); log("timer hidden") end
end
-- the stage counts from its start line; the car is put on the road a good hundred metres before it
local function start_line()
    for _, o in ipairs(FindAllOf("RaceSector") or {}) do if ok(o) and o:GetFullName():find("PersistentLevel") and o.Index == 0 then local l = o:K2_GetActorLocation(); local best, at = 1e18, 1; for i = 1, #road do local q = road[i]; local d = (q[1] - l.X) ^ 2 + (q[2] - l.Y) ^ 2; if d < best then best = d; at = i end end; if best < 3000 ^ 2 then return (at - 1) * 300 end end end
end
local function along() -- metres from the start line, 0 before it
    local pawn = U.GetPlayerController().Pawn; if #road < 100 or not ok(pawn) then return nil end; local l = pawn:K2_GetActorLocation()
    local function near(from, to) local best, at = 1e18, 1; for i = math.max(1, from), math.min(#road, to) do local q = road[i]; local d = (q[1] - l.X) ^ 2 + (q[2] - l.Y) ^ 2 + (q[3] - l.Z) ^ 2; if d < best then best = d; at = i end end; return at, best end
    local at, off; if top.at then at, off = near(top.at - 15, top.at + 15) end; if not at or off > 4000 ^ 2 then at, off = near(1, #road); if off > 6000 ^ 2 then return top.m end end -- far off the road: stay where it was
    local yaw = heading((at - 1) * 300, 300); local q = road[at]; local s = (at - 1) * 300 + (l.X - q[1]) * math.cos(yaw) + (l.Y - q[2]) * math.sin(yaw)
    if not top.start or (top.m < 30 and math.abs(s - top.s) > 5000) then top.start = s end -- the car can still be put in its place in the first moments
    top.at = at; top.s = s; top.m = math.abs(s - top.start) / 100
    if not top.line and (top.looks or 0) < 100 then top.looks = (top.looks or 0) + 1; local z = start_line(); if z and math.abs(z - top.start) < 60000 then top.line = z; log("start line " .. math.floor(math.abs(z - top.start) / 100) .. " m ahead") end end
    if top.line and math.abs(top.line - top.start) > 1000 then return math.max(0, (s - top.line) / 100 * (top.line > top.start and 1 or -1)) end; return top.m
end
local function move_bar()
    if stage_km <= 0 then return end; local w = live("WB_RaceSectorProgress_C"); local m = w and along(); if not m then return end; local total = stage_km * 1000; m = math.min(m, total)
    if top.shown and math.abs(m - top.shown) < 2 and top.bar == w:GetFullName() then return end; top.shown = m; top.bar = w:GetFullName()
    local box, all, wide = w.SectorsBox, 0, {}; local n = box:GetChildrenCount(); for i = 1, n do wide[i] = box:GetChildAt(i - 1).Slot.Size.Value; all = all + wide[i] end; if all <= 0 then return end
    local x = m / total * all; local left = x
    for i = 1, n do local c = box:GetChildAt(i - 1); local p = math.max(0, math.min(1, left / wide[i])); left = left - wide[i]; local k = p >= 1 and c.SectorCompletedColor or c.SectorStartedColor; c.RaceSectorProgressBar:SetPercent(p); c.RaceSectorProgressBar:SetFillColorAndOpacity({ R = k.R, G = k.G, B = k.B, A = k.A }) end
    w.UserProgressionCursor:SetVisibility(4); w.UserProgressionCursor:SetRenderTranslation({ X = x, Y = 0 }); w.YourKmText:SetText(FText(string.format("%.1f", m / 1000)))
end
local function silence()
    local a = live("PacenoteAudioComponent"); if a then a:SetComponentTickEnabled(false) end -- the game's own co-driver
    for _, c in ipairs(FindAllOf("WB_PacenoteCanvas_C") or {}) do pcall(function() if c:GetFullName():find("Transient") then c:SetVisibility(1) end end) end
end

-- Rally, Time Attack and Free Practice are left to the game: its own co-driver, voice and signs. Only the notes he reads are yours, if you picked a set: they are put into
-- the game's own table (in memory, no file is changed). He reads straight from it. Online, or with nothing picked, the game's own calls are there
local stock, given = {}, {}
local function calls_of(t)
    local all = {}; for _, n in ipairs(t:GetRowNames()) do local q = t:FindRow(n); local w = {}; local a = q.TokenList.Tokens; for i = 1, #a do w[i] = a[i]:ToString() end; all[#all + 1] = { q.SplineDistanceM, q.LengthM, q.LinkToNext, w } end; return all
end
local function print_of(all) local s = {}; for i, c in ipairs(all) do s[i] = string.format("%.0f %s %s", c[1], tostring(c[3]), table.concat(c[4], ",")) end; return table.concat(s, "/") end
local function fill(t, all)
    t:EmptyTable()
    for i, c in ipairs(all) do local n = string.format("R%04d", i - 1); t:AddRow(n, { SplineDistanceM = c[1], LengthM = c[2] }); local q = t:FindRow(n); q.LinkToNext = c[3]; local w = {}; for k, x in ipairs(c[4]) do w[k] = FName(x) end; q.TokenList.Tokens = w end
end
local function picked_calls(name)
    local f = io.open(link .. "calls/" .. name .. ".txt", "r"); if not f then return nil end; local all, whole = {}, false
    for l in f:lines() do if l == "end" then whole = true else local d, m, k, w = l:match("^call|([%d.]+)|([%d.]+)|(%d)|(.+)$"); if d then local t = {}; for x in w:gmatch("[^,]+") do t[#t + 1] = x end; all[#all + 1] = { d + 0.0, m + 0.0, k == "1", t } end end end; f:close()
    return whole and #all > 0 and all or nil
end
-- He reads the table when you get into the car and keeps that. So after a change he is told that you got in again, and he reads it anew; also once each time you get in, in case the change came just before
local seat, look = "", ""
local function own_notes(alone)
    local s = live("PacenoteStateComponent"); local t = s and s.Table; if not ok(t) then return end; local name = t:GetFName():ToString(); local car = ok(s.Pawn) and s.Pawn:GetFullName() or ""
    local want = alone and picked_calls(name) or nil; local rows = t:GetRowNames(); local first = #rows > 0 and t:FindRow(rows[1]).SplineDistanceM or 0
    local key = name .. id .. #rows .. "/" .. first .. (want and print_of(want) or ""); local again = false
    if key ~= look then
        local now = calls_of(t); local is = print_of(now); if given[name] ~= is then stock[name] = now; given[name] = nil end -- as the game loaded it
        if want then if print_of(want) ~= is then fill(t, want); given[name] = print_of(calls_of(t)); again = true; log("the game's co-driver has your notes: " .. #want .. " calls in " .. name .. (car ~= "" and ", read again" or "")) end
        elseif given[name] then fill(t, stock[name]); given[name] = nil; again = true; log("the game's own notes are back in " .. name) end
        rows = t:GetRowNames(); first = #rows > 0 and t:FindRow(rows[1]).SplineDistanceM or 0; look = name .. id .. #rows .. "/" .. first .. (want and print_of(want) or "")
    end
    if car ~= "" and (again or seat ~= car and given[name]) then s:OnPossessedPawnChanged(s.Pawn, s.Pawn) end; seat = car
end

local function stage_length()
    for _, w in ipairs(FindAllOf("WB_RaceSectorProgress_C") or {}) do local good, km = pcall(function() return w:GetFullName():find("Transient") and tonumber((w.YourKmText_1:GetText():ToString():gsub(",", "."))) end); if good and km and km > 0 then stage_km = km end end
end

local function read_app()
    local f = io.open(link .. "hud.txt", "r"); if not f then return end; local t = {}; local whole = false
    for line in f:lines() do if line == "end" then whole = true else local k, v = line:match("^(%S+) ?(.*)$"); if k then t[k] = v end end end; f:close()
    if whole then app = t; if t.seq ~= app_seq then app_seq = t.seq; app_seen = os.time() end end
end

-- The app does the listening. When it isn't there the game opens it, out of sight; not again after you quit it yourself
local tries, tried, begun, closed, awake, stepped = 0, 0, os.time(), false, 0, os.time() -- awake: when the game last came back from loading; it stands still meanwhile, and so does the talk between the two
local function need_app()
    local now = os.time(); if now - app_seen <= 3 then if app.bye == "1" then closed = true else tries = 0; closed = false end end
    if closed or now - app_seen < 6 or now - awake < 4 or tries >= 3 or now - tried < 25 then return end; tries = tries + 1; tried = now
    local f = io.open(here .. "app.txt", "r"); local exe = f and f:read("l"); if f then f:close() end; exe = exe and exe:gsub("[\r\n]+$", "") or here .. "..\\ACR Recce.exe"
    f = io.open(exe, "r"); if not f then log("can't find the app: " .. exe); return end; f:close(); write("hide.txt", "1"); log("opening the app"); os.execute('start "" "' .. exe:gsub("/", "\\") .. '"')
end
no_app = function(s) local now = os.time(); return not closed and (now - tried < 20 or now - begun < 30 or now - awake < 8) and "Starting ACR Recce..." or s end

-- ------------------------------------------------------------------ traffic, chosen in Session Settings before the session
local CARS = { [0] = "None", "A few cars", "Busy road", "Traffic jam" }
local pick, row, clicks, picked, turn, down = nil, nil, 0, 0, 0, false -- turn: one step on or back, asked for by a key or a click
-- a line in the game's own Session Settings, drawn with the game's own kind of line. Its values come from inside
-- the game, so buttons of ours lie over it: the name, back and on. Moving left or right lands on one of those, which counts as a press
local function build_row(cat)
    local last; for _, x in ipairs(FindAllOf("WB_OptionSetting_C") or {}) do pcall(function() if x:GetFullName():find(cat:GetFullName():match("%S+$"), 1, true) and x.EntryId:ToString() == "RacePenalty" then last = x end end) end
    if not last then return nil end
    local o = StaticFindObject("/Script/UMG.Default__WidgetBlueprintLibrary"):Create(cat, last:GetClass(), nil); if not ok(o) then return nil end; o.bShouldRegisterToManager = false
    local tree = cat.WidgetTree; local over, line = make("Overlay", tree), make("HorizontalBox", tree); local q = { cat = cat, over = over, o = o, b = {} }
    for i, wide in ipairs({ 543, 150, 120 }) do
        local b = make("Button", tree); b:SetBackgroundColor({ R = 0, G = 0, B = 0, A = 0 }); q.b[i] = b; local s = line:AddChildToHorizontalBox(b); s:SetSize({ SizeRule = 1, Value = wide }); s:SetHorizontalAlignment(0); s:SetVerticalAlignment(0)
    end
    for _, w in ipairs({ o, line }) do local s = over:AddChildToOverlay(w); s:SetHorizontalAlignment(0); s:SetVerticalAlignment(0) end
    o:SetVisibility(3); cat.WidgetTree.RootWidget:AddChildToVerticalBox(over); o.SettingTextBlock:SetText(FText("Traffic"))
    try("row navigation", function() local n, back, on = q.b[1], q.b[2], q.b[3]; last:SetNavigationRuleExplicit(3, n); n:SetNavigationRuleExplicit(2, last); n:SetNavigationRuleExplicit(0, back); n:SetNavigationRuleExplicit(1, on) end)
    log("traffic is in Session Settings"); return q
end
local function show_row(on)
    if row and not (ok(row.over) and ok(row.cat)) then row = nil end
    if not row and on then for _, c in ipairs(FindAllOf("WB_SettingCategory_C") or {}) do if c:GetFullName():find("BUTTON_RACEOPTIONS") and c:IsVisible() then row = build_row(c); break end end end
    if not row then return false end
    if row.on ~= on then row.on = on; row.over:SetVisibility(on and 0 or 1) end
    return on and row.cat:IsVisible() and row.cat:IsActivated()
end
local function show_pick(on)
    local listed = show_row(on)
    if not on then turn = 0; pick = nil; return end; if not pick then pick = {}; turn = 0 end
    local alive = os.time() - app_seen <= 3; if alive and (not pick.held or os.time() - pick.held > 1) then pick.n = tonumber(app.cars) or pick.n end
    if turn ~= 0 then local by = turn; turn = 0; if alive then pick.n = ((pick.n or 0) + by) % 4; pick.held = os.time(); clicks = clicks + 1; picked = pick.n end end
    local name = CARS[pick.n or 0] or "None"
    if listed then
        local v = alive and name:upper() or no_app("OPEN ACR RECCE.EXE"); if row.was ~= v then row.was = v; row.o.SettingValueBlock:SetText(FText(v)) end
    end
end
local function watch_pick() -- every frame: a click is short
    local d, by = false, 1
    if row and row.on and ok(row.over) then
        local lit = false; for _, b in ipairs(row.b) do if b:IsHovered() or b:HasKeyboardFocus() then lit = true end end
        if row.lit ~= lit then if row.lit ~= nil or lit then row.o:PlayAnimation(row.o.FocusAnimation, 0, 1, lit and 0 or 1, 1, false) end; row.lit = lit end
        for i, b in ipairs(row.b) do if b:IsPressed() then d = true; by = i == 2 and -1 or 1 end end
        if not d and not down then for i = 2, 3 do if row.b[i]:HasKeyboardFocus() then if row.here then row.due = { i == 2 and -1 or 1, 6 } end; row.b[1]:SetKeyboardFocus() end end end -- arriving from the line above changes nothing
        row.here = row.b[1]:HasKeyboardFocus()
        if row.due then row.due[2] = row.due[2] - 1; if not (row.cat:IsActivated() and row.cat:IsVisible()) then row.due = nil elseif row.due[2] <= 0 then turn = row.due[1]; row.due = nil end end -- leaving with Esc also passes over the buttons
    end
    if d and not down then turn = by end; if not d and down and row and row.on then for i = 2, 3 do if row.b[i]:HasKeyboardFocus() then row.b[1]:SetKeyboardFocus() end end end; down = d
end

-- ------------------------------------------------------------------ which notes to drive with
-- In Recce the Personal Leaderboards tile is called Pacenotes, and its page (always empty in Recce) lists your sets of notes for the stage
local stage_name, stage_len, board, nset, npick, nfor, held = "", 0, nil, 0, "", "", nil
local menu_name, menu_len = "", 0 -- the stage last seen in the menu, in any mode
local function label(t, s) if ok(t) and t:GetText():ToString() ~= s then t:SetText(FText(s)) end end
local function sets() -- what the app says about the stage shown here
    local l = {}; if os.time() - app_seen > 3 or app.setfor ~= stage_name then return nil end
    for i = 1, tonumber(app.sets) or 0 do local file, title, about = (app["set" .. i] or ""):match("^(.-)|(.-)|(.*)$"); if file then l[#l + 1] = { file = file, title = title, about = about, on = tostring(i) == app.setat } end end; return l
end
local function read_stage()
    for _, b in ipairs(FindAllOf("WB_HubTrackButton_C") or {}) do pcall(function()
        if not b:GetFullName():find("Transient") or not b:IsVisible() then return end; local function t(n) return b[n]:GetText():ToString() end
        local km = tonumber((t("VariantLengthTextBlock"):gsub(",", "."))); if km then menu_name = (t("StageNameTextBlock") .. " - " .. t("VariantStageNameTextBlock") .. " @ " .. t("TrackStartLocation")):gsub("[|\r\n]", " "); menu_len = km end
    end) end
    if recce and menu_name ~= "" then stage_name = menu_name; stage_len = menu_len end
end
local function name_tile()
    for _, b in ipairs(FindAllOf("WB_HubLocalLeaderboardsButton_C") or {}) do pcall(function()
        if not b:GetFullName():find("Transient") or not b:IsVisible() then return end; if b.ButtonText:ToString() ~= "Pacenotes" then b:SetButtonText(FText("Pacenotes")) end
        local l = sets(); local now; for _, x in ipairs(l or {}) do if x.on then now = x end end
        label(b.PersonalRecordTitle, "You drive with"); label(b.RecordValue, not l and (os.time() - app_seen > 3 and no_app("Open ACR Recce.exe") or "...") or now and now.title or "New notes")
        label(b.CarBestTitle, now and "Written" or ""); label(b.CarBestValue, now and now.about or ""); label(b.DifferenceTitle, l and #l > 0 and "Sets of notes" or ""); label(b.DifferenceValue, l and #l > 0 and (app.setall or tostring(#l)) or "")
    end) end
end
local ROWS = 7
local function build_board(page)
    local sel = page.WB_Selection; if not ok(sel) then return nil end; local under = sel:GetParent(); local tree = page.WidgetTree; local font = StaticFindObject(FONT)
    local all = make("CanvasPanel", tree); local q = { page = page, sel = sel, all = all, rows = {} }; local s = under:AddChildToCanvas(all); s:SetAnchors({ Minimum = { X = 0, Y = 0 }, Maximum = { X = 1, Y = 1 } }); s:SetOffsets({ Left = 0, Top = 0, Right = 0, Bottom = 0 }); s:SetZOrder(50)
    local function put_in(x, y, w, h, c) local z = all:AddChildToCanvas(c); z:SetPosition({ X = x, Y = y }); z:SetSize({ X = w, Y = h }); return c end
    local function text(x, y, w, size, c, just) local t = make("TextBlock", tree); if ok(font) then t.Font.FontObject = font end; t.Font.Size = size; t:SetJustification(just or 0); t:SetColorAndOpacity({ SpecifiedColor = rgb(c), ColorUseRule = 0 }); t:SetVisibility(3); return put_in(x, y, w, size * 2, t) end
    sel:SetRenderOpacity(0); text(100, 130, 1200, 34, WHITE):SetText(FText("PACENOTES")); q.head = text(100, 190, 1700, 19, { 0.75, 0.75, 0.75 })
    for i = 1, ROWS do
        local y = 246 + (i - 1) * 92; local r = { back = make("Border", tree), edge = make("Border", tree), b = make("Button", tree) }; r.back:SetBrushColor(rgb(DARK, 0.6)); r.edge:SetBrushColor(rgb({ 0.72, 0.01, 0.01 }, 1)); r.back:SetVisibility(1); r.edge:SetVisibility(1)
        put_in(100, y, 1720, 84, r.back); put_in(100, y, 6, 84, r.edge); r.title = text(130, y + 9, 800, 24, WHITE); r.about = text(130, y + 48, 1000, 15, { 0.6, 0.6, 0.6 }); r.mark = text(1290, y + 22, 500, 20, { 0.1, 0.62, 0.22 }, 2)
        r.b:SetBackgroundColor({ R = 0, G = 0, B = 0, A = 0 }); put_in(100, y, 1720, 84, r.b); r.b:SetVisibility(1); q.rows[i] = r
    end
    log("pacenotes page"); return q
end
local function show_board()
    if board and not (ok(board.page) and ok(board.all) and board.page:IsActivated()) then if ok(board.sel) then board.sel:SetRenderOpacity(1) end; if ok(board.all) then board.all:RemoveFromParent() end; board = nil end
    if not board then for _, p in ipairs(FindAllOf("WB_GenericLeaderboardPage_C") or {}) do local good = false; pcall(function() good = p:GetFullName():find("Transient") and p:GetFName():ToString():find("^LocalLeaderboards") and p:IsActivated() and p:IsVisible() end); if good then board = build_board(p); break end end end
    if not board then return end
    local l = sets(); label(board.head, not l and (os.time() - app_seen > 3 and no_app("Open ACR Recce.exe to see your notes") or "") or #l == 0 and "No notes for this stage yet. Your next drive writes the first ones" or "Choose the notes you want to drive with, then go back and start")
    local n = l and #l or 0; if n > ROWS - 1 then n = ROWS - 1 end; local want = {}; local blank = false; for i = 1, n do want[i] = l[i]; if l[i].about == "empty" then blank = true end end; if n > 0 and not blank then -- one empty notebook at a time is enough
         want[n + 1] = { file = "new", title = "+  New notes", about = "An empty notebook for this stage. The others are kept", on = false } end
    if held and os.time() - held.at > 4 then held = nil end; if held and l then for _, x in ipairs(l) do if x.on and (x.file == held.file or held.file == "new" and x.file ~= held.was) then held = nil; break end end end
    for i, r in ipairs(board.rows) do
        local x = want[i]; r.file = x and x.file; local on = x and (held and held.file == x.file or not held and x.on) or false; local k = x and x.title .. "|" .. x.about .. "|" .. tostring(on) or ""
        if r.was ~= k then r.was = k; r.look = nil; for _, w in ipairs({ r.back, r.title, r.about, r.mark }) do w:SetVisibility(x and 3 or 1) end; r.b:SetVisibility(x and 0 or 1); if x then r.title:SetText(FText(x.title)); r.about:SetText(FText(x.about)); end; if on then board.at = i end end
        r.on = on
    end
    if n > 0 and not board.focused then board.focused = true; board.rows[board.at or 1].b:SetKeyboardFocus() end
end
-- green: the notes you drive with. Red: the line the mouse or the keys are on, one at most
local function colour_board()
    local over, keys; for i, r in ipairs(board.rows) do if r.file then if r.b:IsHovered() then over = i end; if r.b:HasKeyboardFocus() then keys = i end end end
    if over then board.by_keys = false; if keys ~= over then board.rows[over].b:SetKeyboardFocus(); keys = over end elseif keys and board.keys and keys ~= board.keys then board.by_keys = true end; board.keys = keys or board.keys
    local at = over or board.by_keys and keys
    for i, r in ipairs(board.rows) do if r.file then
        local look = (r.on and 2 or 0) + (i == at and 1 or 0)
        if r.look ~= look then r.look = look; local lit, on = i == at, r.on
            r.back:SetBrushColor(rgb(lit and { 0.2, 0.012, 0.012 } or on and { 0.01, 0.07, 0.03 } or DARK, (lit or on) and 0.85 or 0.6)); r.edge:SetBrushColor(rgb(on and { 0.1, 0.62, 0.22 } or RED)); r.edge:SetVisibility((lit or on) and 3 or 1)
            r.mark:SetText(FText(on and "YOU DRIVE WITH THESE" or lit and (r.file == "new" and "CLICK TO START NEW" or "CLICK TO CHOOSE") or "")); r.mark:SetColorAndOpacity({ SpecifiedColor = rgb(on and { 0.1, 0.62, 0.22 } or WHITE), ColorUseRule = 0 })
        end
    elseif r.look then r.look = nil; r.edge:SetVisibility(1) end end
end
local function watch_board() -- every frame: a click is short, and the colour must follow the mouse at once
    if not ok(board.all) then return end; colour_board(); local hit; for _, r in ipairs(board.rows) do if r.file and r.b:IsPressed() then hit = r end end
    if hit and not board.down then local was; for _, x in ipairs(sets() or {}) do if x.on then was = x.file end end; if hit.file ~= was and not held then nset = nset + 1; npick = hit.file; nfor = stage_name; held = { file = hit.file, was = was, at = os.time() }; log("notes picked: " .. npick); board.down = true; show_board(); if board then colour_board() end; return end end; board.down = hit ~= nil
end

-- ------------------------------------------------------------------ the Pacenotes page of the main menu
-- Your stages on the left, the sets of the one picked on the right. The app writes them to library.txt and does what is clicked
local GREEN = { 0.1, 0.62, 0.22 }
local shelf, page, aset, apick = { no = "", list = {} }, nil, 0, ""
local function read_shelf()
    if not app.lib or app.lib == shelf.no or os.time() - app_seen > 3 then return end; local f = io.open(link .. "library.txt", "r"); if not f then return end
    local list, whole = {}, false
    for l in f:lines() do
        if l == "end" then whole = true end; local name, about = l:match("^stage|(.-)|(.*)$"); if name then list[#list + 1] = { name = name, about = about, sets = {} } end
        local file, title, say, all, rec = l:match("^set|(.-)|(.-)|(.-)|(%d)|(%d)$"); if file and #list > 0 then local t = list[#list].sets; t[#t + 1] = { file = file, title = title, about = say, all = all == "1", rec = rec == "1" } end
    end; f:close(); if whole then shelf = { no = app.lib, list = list }; if page then page.dirty = true end end
end
local STAGES, SETS = 7, 7
local function send(what, file) aset = aset + 1; apick = what .. "|" .. file; page.sent = os.time(); log("pacenotes: " .. apick) end
local function close_page()
    if not page then return end; local p = page; page = nil
    try("close pacenotes", function() if ok(p.all) then p.all:RemoveFromParent() end; if ok(p.menu) then p.menu:SetVisibility(4) end; for _, b in ipairs(tiles) do if ok(b) and b.ButtonName:ToString() == "Pacenotes" then b:SetKeyboardFocus() end end end)
end
local function build_page()
    local m; for _, x in ipairs(FindAllOf("WB_MainMenu_C") or {}) do local good, on = pcall(function() return ok(x) and x:GetFullName():find("Transient") and x:IsVisible() end); if good and on then m = x end end; m = m or live("WB_MainMenu_C"); if not m then return end; local tree = m.WidgetTree; local font = StaticFindObject(FONT); local all = make("CanvasPanel", tree); local q = { m = m, menu = m.MenuContentCanvas, all = all, rows = {}, stage = 1, from = 0, sfrom = 0, dirty = true }
    if not ok(q.menu) then q.menu = tree.RootWidget:GetChildAt(0) end
    local s = tree.RootWidget:AddChildToCanvas(all); s:SetAnchors({ Minimum = { X = 0, Y = 0 }, Maximum = { X = 1, Y = 1 } }); s:SetOffsets({ Left = 0, Top = 0, Right = 0, Bottom = 0 }); s:SetZOrder(50)
    local function put_in(x, y, w, h, c) local z = all:AddChildToCanvas(c); z:SetPosition({ X = x, Y = y }); z:SetSize({ X = w, Y = h }); return c end
    local function text(x, y, w, size, c, just) local t = make("TextBlock", tree); if ok(font) then t.Font.FontObject = font end; t.Font.Size = size; t:SetJustification(just or 0); t:SetColorAndOpacity({ SpecifiedColor = rgb(c), ColorUseRule = 0 }); t:SetVisibility(3); return put_in(x, y, w, size * 2, t) end
    local back = make("Border", tree); back:SetBrushColor(rgb(DARK, 0.86)); local bs = all:AddChildToCanvas(back); bs:SetAnchors({ Minimum = { X = 0, Y = 0 }, Maximum = { X = 1, Y = 1 } }); bs:SetOffsets({ Left = 0, Top = 0, Right = 0, Bottom = 0 })
    text(100, 70, 1200, 34, WHITE):SetText(FText("PACENOTES")); q.head = text(100, 130, 1720, 19, { 0.75, 0.75, 0.75 }); text(100, 184, 700, 17, WHITE):SetText(FText("YOUR STAGES")); q.of = text(840, 184, 980, 17, WHITE); q.said = text(100, 980, 1720, 19, { 1, 0.75, 0.15 })
    local function row(kind, x, y, w, h)
        local r = { kind = kind, back = make("Border", tree), edge = make("Border", tree), b = make("Button", tree) }; put_in(x, y, w, h, r.back); put_in(x, y, 6, h, r.edge)
        r.title = text(x + 26, y + (h > 70 and 9 or 11), w - 40, h > 70 and 22 or 19, WHITE); r.about = text(x + 26, y + 47, w - 40, 14, { 0.6, 0.6, 0.6 }); r.mark = text(x + w - 420, y + 24, 400, 17, WHITE, 2)
        r.b:SetBackgroundColor({ R = 0, G = 0, B = 0, A = 0 }); put_in(x, y, w, h, r.b); for _, c in ipairs({ r.back, r.edge, r.title, r.about, r.mark, r.b }) do c:SetVisibility(1) end; q.rows[#q.rows + 1] = r; return r
    end
    for i = 1, STAGES do row("stage", 100, 222 + (i - 1) * 92, 700, 84).n = i end; for i = 1, SETS do row("set", 840, 222 + (i - 1) * 92, 980, 84).n = i end
    row("back", 100, 896, 220, 60); row("more", 340, 896, 460, 60); row("open", 840, 896, 560, 60)
    q.menu:SetVisibility(1); log("pacenotes page of the main menu"); return q
end
local function fill_page()
    local alive = os.time() - app_seen <= 3; local list = alive and shelf.list or {}; local n = #list; if page.stage > n then page.stage = 1 end; if page.from >= n then page.from = 0 end; local st = list[page.stage]
    label(page.head, not alive and no_app("ACR Recce.exe isn't running. Open it to see your notes") or n == 0 and "You have no pacenotes yet. Drive a stage under Racing, Recce to write some, or write them by hand" or "Pick a stage, then the notes your co-driver reads there"); label(page.of, st and st.name:upper() or "")
    local said = alive and app.said or ""; if page.said0 == nil then page.said0 = said .. (app.saidno or "") end; label(page.said, page.said0 == said .. (app.saidno or "") and "" or said)
    if not page.dirty and page.alive == alive then return end; page.dirty = false; page.alive = alive
    local want = {}; if st then
        local any = false; for _, x in ipairs(st.sets) do any = any or x.all end; local blank = false; for _, x in ipairs(st.sets) do blank = blank or x.about == "empty" end
        want[1] = { title = "The game's own notes", about = "Read by the game's co-driver. Recce still opens your notes", what = "game", file = st.sets[1] and st.sets[1].file or "", on = not any }
        local room = SETS - 1 - (blank and 0 or 1); local first = math.max(0, math.min(page.sfrom, #st.sets - room)); if #st.sets > room and page.sfrom == 0 then for i, x in ipairs(st.sets) do if x.all and i > room then first = i - room end end end
        for i = 1, math.min(room, #st.sets) do local x = st.sets[first + i]; want[#want + 1] = { title = x.title, about = x.about == "empty" and "Empty. Your next Recce writes it" or x.about, what = "use", file = x.file, on = x.all, rec = x.rec } end
        if not blank then want[#want + 1] = { title = "+  New notes", about = "Empty, for your next Recce. The others are kept", what = "new", file = st.sets[1] and st.sets[1].file or "" } end
    end
    for _, r in ipairs(page.rows) do
        local x; if r.kind == "stage" then local i = page.from + r.n; local y = list[i]; x = y and { title = y.name, about = y.about, at = i, on = i == page.stage } elseif r.kind == "set" then x = want[r.n]
        elseif r.kind == "back" then x = { title = "Back" } elseif r.kind == "more" then x = n > STAGES and { title = "More stages  (" .. (page.from + 1) .. " to " .. math.min(n, page.from + STAGES) .. " of " .. n .. ")" } or nil else x = alive and { title = "Open the editor", what = "open" } or nil end
        r.x = x; r.look = nil; for _, w in ipairs({ r.back, r.title, r.about, r.mark }) do w:SetVisibility(x and 3 or 1) end; r.b:SetVisibility(x and 0 or 1); if not x then r.edge:SetVisibility(1) else r.title:SetText(FText(x.title)); r.about:SetText(FText(x.about or "")) end
    end
    if not page.focused then page.focused = true; for _, r in ipairs(page.rows) do if r.x and (r.x.on or n == 0) then r.b:SetKeyboardFocus(); break end end end
end
local function press_page(r)
    local x = r.x; if r.kind == "back" then close_page(); return end
    if r.kind == "stage" then page.stage = x.at; page.sfrom = 0 elseif r.kind == "more" then page.from = page.from + STAGES; if page.from >= #shelf.list then page.from = 0 end; page.stage = page.from + 1
    elseif r.kind == "open" then local st = shelf.list[page.stage]; local f = ""; for _, y in ipairs(st and st.sets or {}) do if y.all or f == "" or y.rec and f == st.sets[1].file then f = y.file; if y.all then break end end end; send("open", f)
    elseif not x.on then -- shown at once, the app needs a second or two
        send(x.what, x.file); local st = shelf.list[page.stage]; for _, y in ipairs(st.sets) do if x.what == "game" then y.all = false elseif x.what == "use" then y.rec = y.file == x.file; if y.about ~= "empty" or not y.rec then y.all = y.rec and y.about ~= "empty" end end end; page.said0 = nil; label(page.said, "")
    end
    page.dirty = true; fill_page()
end
local function watch_page() -- every frame, like the other list
    if not (ok(page.all) and ok(page.m)) then page = nil; return end; local over, keys, hit
    for i, r in ipairs(page.rows) do if r.x then if r.b:IsHovered() then over = i end; if r.b:HasKeyboardFocus() then keys = i end; if r.b:IsPressed() then hit = r end end end
    if over and over ~= page.over then page.rows[over].b:SetKeyboardFocus(); keys = over end; page.over = over; page.keys = keys or page.keys
    for i, r in ipairs(page.rows) do if r.x then
        local lit, on = i == page.keys, r.x.on; local look = (lit and 1 or 0) + (on and 2 or 0)
        if r.look ~= look then r.look = look; local c = r.kind == "set" and GREEN or WHITE
            r.back:SetBrushColor(rgb(lit and { 0.2, 0.012, 0.012 } or on and (r.kind == "set" and { 0.01, 0.07, 0.03 } or { 0.05, 0.05, 0.055 }) or DARK, (lit or on) and 0.95 or 0.7)); r.edge:SetBrushColor(rgb(on and c or RED)); r.edge:SetVisibility((lit or on) and 3 or 1)
            r.mark:SetText(FText(r.kind ~= "set" and "" or on and "IN USE" or r.x.rec and "NEXT IN RECCE" or lit and "CLICK TO USE" or "")); r.mark:SetColorAndOpacity({ SpecifiedColor = rgb(on and GREEN or r.x.rec and GREY or WHITE), ColorUseRule = 0 })
        end
    end end
    if hit and not page.down and page.ready then page.down = true; press_page(hit); return end; page.down = hit ~= nil; if not hit then page.ready = true end
end
local function page_step()
    if open_page then open_page = false; escape = false; if not page then page = build_page() end end
    if page and not (ok(page.all) and ok(page.m)) then page = nil end; if not page then escape = false; return end
    if escape then escape = false; close_page(); return end; if page.menu:GetVisibility() ~= 1 then close_page(); return end
    read_shelf(); fill_page()
end

-- ------------------------------------------------------------------ what the app needs to know about a stage
-- Its road, where it starts and ends, and which table the co-driver reads. All of that is in the running game, so the first time a stage loads it is written down for the app, once per stage
local noted, before, same = "", "", 0
local function learn()
    local s = live("PacenoteStateComponent"); local g = live("BC_RaceGameState_C"); if not s or not g then return end; local t, a = s.Table, s.SplineActor; if not ok(t) or not ok(a) then return end
    local name = g.TravelTrackId:ToString(); if not name:find("^[%w_]+$") or name == "None" then return end; local tab = t:GetFullName():match("(/%S-)%."); if not tab or noted == name .. tab then return end
    local spline = a.CenterSpline; local function at(o) local l = o:K2_GetActorLocation(); if l.X == 0 and l.Y == 0 then return nil end; return spline:GetDistanceAlongSplineAtSplineInputKey(spline:FindInputKeyClosestToWorldLocation(l)) / 100 end
    local line, finish, last = nil, nil, 0; for _, o in ipairs(FindAllOf("RaceSector") or {}) do if ok(o) and o:GetFullName():find("PersistentLevel") then local d = at(o); if not d then return end; if o.Index == 0 then line = d elseif o.Index > last then last = o.Index; finish = d end end end
    if not line or not finish or finish <= line then return end
    local start; for _, o in ipairs(FindAllOf("BC_CompleStartTargetPoint_C") or {}) do if ok(o) and o:GetFullName():find("PersistentLevel") then local d = at(o); if d and d <= line and (not start or d > start) then start = d end end end; if not start then return end
    local now = calls_of(t); local n = t:GetFName():ToString(); if given[n] and given[n] == print_of(now) then now = stock[n] end; local fin, stop = 0, 0
    for _, c in ipairs(now) do for _, w in ipairs(c[4]) do if w == "Finish" and fin == 0 then fin = c[1] elseif w == "StopAtMarshals" then stop = c[1] end end end
    local alone = live("BC_RaceEventFreePractice_C") ~= nil -- a rally has several stages, the menu names only one
    local head = string.format("stage %s|%s|%.2f|%s|%.2f|%.2f|%.2f|%.2f|%.2f", name, alone and menu_name or "", alone and menu_len or 0, tab, start, line, finish, fin, stop)
    if head ~= before then before = head; same = 0; return end; same = same + 1; if same < 3 then return end -- while a stage loads, the game first shows another one's table
    local file = link .. "learned/" .. name .. ".txt"; local f = io.open(file, "r"); if f then local was = f:read("l"); f:close(); if was == head then noted = name .. tab; return end end
    local len = spline:GetSplineLength(); local p = { head }; local function put(d) local q = spline:GetLocationAtDistanceAlongSpline(d, 1); p[#p + 1] = string.format("%.2f %.2f %.2f %.2f", d / 100, q.X / 100, q.Z / 100, q.Y / 100) end
    for d = 0, len - 1, 300 do put(d) end; put(len); f = io.open(file, "w"); if not f then return end; f:write(table.concat(p, "\n") .. "\nend\n"); f:close(); noted = name .. tab; log("this stage's road is written down for the app: " .. name)
end

-- ------------------------------------------------------------------ moving the notebook: move the mouse and a pointer shows, then drag the page
local LAYOUT, mouse = StaticFindObject("/Script/UMG.Default__WidgetLayoutLibrary"), { at = 0 }
local LEFT_BUTTON = { KeyName = FName("LeftMouseButton") }
local function let_go(pc) if mouse.shown then mouse.shown = false; if ok(pc) then pc.bShowMouseCursor = mouse.before; pc.CurrentMouseCursor = 1 end end end
local function save_spot() local f = io.open(link .. "place.txt", "w"); if f then f:write(string.format("%.4f %.4f %s\n", hud.spot[1], hud.spot[2], app.side or "right")); f:close() end end
local function drag()
    local w = U.GetWorld(); local pc = U.GetPlayerController(); if not ok(w) or not ok(pc) then return end
    if hud.vis ~= 3 or not ok(hud.w) then if mouse.hold then mouse.hold = nil; save_spot() end; let_go(pc); return end
    local dx, dy = {}, {}; pc:GetInputMouseDelta(dx, dy); local mx, my = dx.DeltaX or 0, dy.DeltaY or 0
    local p = LAYOUT:GetMousePositionOnViewport(w); local x, y = p.X, p.Y; local now = os.clock()
    if math.abs(mx) + math.abs(my) > 0.5 or mouse.x and math.abs(x - mouse.x) + math.abs(y - mouse.y) > 3 then
        mouse.moved = (mouse.moved or 0) + 1; if mouse.moved > 2 then mouse.at = now; if not mouse.shown then mouse.shown = true; mouse.before = pc.bShowMouseCursor; pc.bShowMouseCursor = true end end
    elseif now - mouse.at > 0.3 then mouse.moved = 0 end
    mouse.x, mouse.y = x, y; if not mouse.shown then return end
    local size, scale = LAYOUT:GetViewportSize(w), LAYOUT:GetViewportScale(w); if scale <= 0 then return end; local roomx, roomy = size.X / scale - BOOK_W, size.Y / scale - BOOK_H; if roomx < 1 or roomy < 1 then return end
    local left, top = hud.spot[1] * roomx, hud.spot[2] * roomy; local over = x > left and x < left + BOOK_W and y > top and y < top + BOOK_H; local down = pc:IsInputKeyDown(LEFT_BUTTON)
    if down and not mouse.down and over then mouse.hold = { x - left, y - top } end
    if mouse.hold then
        if down then mouse.at = now; hud.spot = { math.max(0, math.min(1, (x - mouse.hold[1]) / roomx)), math.max(0, math.min(1, (y - mouse.hold[2]) / roomy)) }; spot = hud.spot; lay(hud)
        else mouse.hold = nil; save_spot(); log(string.format("notebook moved to %.2f %.2f", hud.spot[1], hud.spot[2])) end
    end
    mouse.down = down; local look = mouse.hold and 11 or over and 10 or 1; if mouse.look ~= look then mouse.look = look; pc.CurrentMouseCursor = look end
    if not mouse.hold and now - mouse.at > (over and 6 or 2.5) then let_go(pc) end
end

local tick, busy, frame, driving, next_step = 0, false, 0, false, 0
local function step()
    tick = tick + 1; if os.time() - stepped >= 2 then awake = os.time() end; stepped = os.time()
    if enter then if world_name:find("^MainMenu") then try("enter", on_enter) else enter = false end end
    if hud and hud.vis == 3 and G:IsGamePaused(U.GetWorld()) and ok(hud.w) then hud.vis = 1; hud.w:SetVisibility(1) end -- the page goes away with Esc
    if world_name:find("^MainMenu") then try("pacenotes", page_step) end
    if recce and stage_name ~= "" and world_name:find("^MainMenu") then try("notes page", show_board) end
    if tick % 5 == 1 then
        local w = U.GetWorld(); if not ok(w) then return end; local name = w:GetFName():ToString()
        if name ~= world_name then world_name = name; hud = nil; pick = nil; row = nil; board = nil; held = nil; page = nil; fresh = {}; tiles = {}; cars = {}; me = nil; tape = { t = {}, f = {}, s = {} }; tails = {}; leads = {}; ghosts = {}; player = nil; playing = false; road = {}; road_for = ""; stage_km = 0; pcall(show_timer, true); top = {}; id = id + 1 end
        local menu = name:find("^MainMenu") ~= nil; local drive = false
        if menu then menu_step() end
        if menu then read_app() end
        if menu and tick % 10 == 1 then try("stage", read_stage) end; if recce and menu then try("notes tile", name_tile) elseif not recce then stage_name = ""; stage_len = 0 end; try("traffic line", function() show_pick(recce and menu and live("FSM_SetupRaceEventClient_C") ~= nil) end)
        if recce then
            if menu or not ok(live("PacenoteStateComponent")) or not live("FSM_PlayerDrivingClient_C") then if tick % 10 == 1 then rename_pages() end
            elseif not live("BC_RaceEventFreePractice_C") then recce = false; log("another mode was started, Recce is off")
            else drive = true; if road_for ~= name then write_road(name) end; silence(); try("start procedure", no_start); try("penalties", no_penalties); try("timer", no_timer); try("progress bar", move_bar); if tick % 15 == 1 or not driving then try("people", through_people) end; if stage_km == 0 then stage_length() end end
        end
        if not menu and tick % 10 == 1 and K:IsStandalone(w) then try("stage data", learn) end
        if not recce and not menu and tick % 5 == 1 then try("your notes", function() own_notes(K:IsStandalone(w)) end) end
        if drive and not hud then hud = build_hud(); log("notebook on screen") end
        driving = drive; if not recce and top.timer then try("timer", function() show_timer(true) end) end
        if hud and hud.side ~= app.side and app.side then os.remove(link .. "place.txt"); if ok(hud.w) then hud.w:RemoveFromParent() end; hud = build_hud() end -- moved in the settings
        if hud and ok(hud.w) then local v = driving and not G:IsGamePaused(w) and 3 or 1; if hud.vis ~= v then hud.vis = v; hud.w:SetVisibility(v) end end
        if menu or drive then read_app(); try("app", need_app) end
        beat = beat + 1
        write("game.txt", "beat " .. beat .. "\nsession " .. (recce and "recce" or "none") .. "\ndrive " .. (driving and 1 or 0) .. "\nid " .. id .. "\ntset " .. clicks .. "\ntpick " .. picked .. (nset > 0 and "\nnpick " .. npick .. "\nnfor " .. nfor or "") .. "\nnset " .. nset .. (aset > 0 and "\napick " .. apick or "") .. "\naset " .. aset .. "\nstage " .. stage_name .. "|" .. stage_len .. "\nlength " .. stage_km .. "\nroad " .. (road_for ~= "" and id or 0) .. "\nend\n")
    end
    if hud and driving then read_app(); if hud.vis == 3 and ok(hud.w) then draw() end end
end
-- one loop only: a second one per mod crashes the game. The cars move every frame, all the rest ten times a second
local function each_frame()
    frame = frame + 1; if pick then try("click", watch_pick) end; if board then try("notes click", watch_board) end; if page then try("pacenotes click", watch_page) end; if os.clock() >= next_step then next_step = os.clock() + 0.1; try("step", step) end
    if hud and driving and not mouse.broken and not try("moving the notebook", drag) then mouse.broken = true end -- once is enough: the rest goes on without it
    local film = false; if #tape.t > 0 then try("replay", function() local m = clock(); film = m ~= nil and m:IsPlaying(false); if film then play_tape(frame) elseif playing then stop_tape() end end) end
    if not film and driving and recce then try("tape", record) end
    if not film and (driving and recce or #cars > 0) then if not try("traffic", function() traffic(driving and recce and os.time() - app_seen <= 3 and tonumber(app.traffic) or driving and recce and #cars or 0, frame) end) then no_cars(); road = {} end end
end
-- The loop stays in the game's own thread. Handing each round over from a second thread could lose one, and then everything here stood still until a restart.
if LoopInGameThreadAfterFrames then LoopInGameThreadAfterFrames(1, function() try("frame", each_frame) end)
else LoopAsync(12, function()
    if busy then return false end; busy = true
    ExecuteInGameThread(function() try("frame", each_frame); busy = false end)
    return false
end) end
try("app", need_app) -- at once, so it is there before the menu is
log("ready, talking through " .. link)
