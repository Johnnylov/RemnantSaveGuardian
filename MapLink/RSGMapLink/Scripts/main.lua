-- RSGMapLink for Remnant II / UE4SS 4. All widget and navigation calls stay on the game thread.
local Route=require("RsgRoute")
local View=require("RsgView")
local Guest=require("RsgGuest")
local Walk=require("RsgWalk")
local dir=assert(os.getenv("LOCALAPPDATA")).."\\RemnantSaveGuardian\\MapLink\\"
local function valid(v) return v and v:IsValid() end
local function read()
    local f=io.open(dir.."target.tsv","rb")
    if not f then return end
    local s=f:read(131073)
    f:close()
    if s and s:sub(1,6)=="RSGG1\t" then return Guest.parse(s,os.time()) end
    return Route.parse(s,os.time())
end

local previous,lastWrite,guestStep="",0,0
local function report(request,status)
    local key=request.session..status..":"..guestStep
    local now=os.time()
    if previous==key and now-lastWrite<3 then return end
    local f=io.open(dir.."status.tsv","wb")
    if f then
        if request.guest then
            f:write("RSGG1\t"..now.."\t"..request.session.."\t"..status.."\t"..guestStep.."\n")
        else
            f:write("RSG1\t"..now.."\t"..request.session.."\t"..status.."\n")
        end
        f:close()
    end
    if previous~=key then print("[RSGMapLink] "..(request.guest and ("guest "..guestStep.." ") or "")..status.."\n") end
    previous,lastWrite=key,now
end

local function position(actor)
    local v=Route.vec(actor:K2_GetActorLocation())
    if v.X~=0 or v.Y~=0 or v.Z~=0 then return v end
end

local function pickup(zone,item,player)
    local nearest,distance=nil,math.huge
    local known,items=pcall(FindAllOf,item.."_C")
    if not known then return end
    for _,a in ipairs(items or {}) do
        if valid(a) and a:IsA("/Script/GunfireRuntime.Item") and a.bOnGround and zone:ContainsActor(a) then
            local p=position(a)
            if p and Route.dist(player,p)<distance then
                nearest,distance=p,Route.dist(player,p)
            end
        end
    end
    return nearest
end

local function walk(pc,player,goal)
    local nav=StaticFindObject("/Script/NavigationSystem.Default__NavigationSystemV1")
    if not valid(nav) then return {} end
    local path=nav:FindPathToLocationSynchronously(pc,player,goal,pc.Pawn,nil)
    if not valid(path) or path:IsPartial() then return {} end
    local count=#path.PathPoints
    if count<2 or count>320 then return {} end
    local points={}
    path.PathPoints:ForEach(function(i,v)
        points[i]=Route.vec(v:get())
    end)
    if #points~=count or not Route.walkable(points,player,goal) then return {} end
    return points
end

local function safeWalk(pc,player,goal)
    local ok,points=pcall(walk,pc,player,goal)
    if ok then return points end
    return {}
end

local function readLadder(component,zone,lib)
    if not valid(component) then return end
    local owner=component:GetOwner()
    if not valid(owner) or not zone:ContainsActor(owner) then return end
    local link=component.Link
    if not valid(link) or not link:IsLinkEnabled() then return end
    local transform=owner:GetTransform()
    return {a=Route.vec(lib:TransformLocation(transform,link.LinkRelativeStart)),
            b=Route.vec(lib:TransformLocation(transform,link.LinkRelativeEnd)),
            direction=tonumber(link.LinkDirection)}
end

local function ladders(zone)
    local links={}
    local lib=StaticFindObject("/Script/Engine.Default__KismetMathLibrary")
    if not valid(lib) then return links end
    for _,component in ipairs(FindAllOf("LadderCacheComponent") or {}) do
        local ok,link=pcall(readLadder,component,zone,lib)
        if ok and link then links[#links+1]=link end
    end
    return links
end

-- Only keep ordinary Lua values across frames. Recheck the approach when moving,
-- and periodically re-read enabled links (including when no ladder was reachable).
local ladderCache
local function detour(key,pc,zone,player,goal)
    local now=os.time()
    local c=ladderCache
    if c and c.key==key and now-c.time<2 and Route.dist(c.goal,goal)<25
        and math.abs(c.player.Z-player.Z)<150 then
        if not c.via then return end
        local via=c.via
        via.points=safeWalk(pc,player,via.entry)
        if #via.points>=2 or Route.atLink(player,via.entry) then return via end
        return
    end
    local ok,links=pcall(ladders,zone)
    local via=ok and Route.ladderPlan(player,goal,links,function(a,b)
        return safeWalk(pc,a,b)
    end) or nil
    ladderCache={key=key,time=now,player=player,goal=goal,via=via}
    return via
end

-- A through-dungeon can have two doors back to the same overworld. Choose a
-- reachable one from the pawn's current side before applying the save's tie-break.
local function door(pc,zone,step,player)
    local best
    for _,component in ipairs(FindAllOf("ZoneLinkComponent") or {}) do
        if valid(component) then
            local actor=component:GetOwner()
            if valid(actor) and zone:ContainsActor(actor) then
                local info=component:GetLinkInfo()
                if info.ZoneID==zone.ID and not info.IsDisabled and info.DestinationZone:ToString()==step.nextKey then
                    local pos=position(actor)
                    if pos then
                        local points=safeWalk(pc,player,pos)
                        if #points<2 then
                            local spawn=component:GetSpawnPoint()
                            local approach=valid(spawn) and position(spawn)
                            if approach and Route.dist(approach,pos)<600 and math.abs(approach.Z-pos.Z)<150 then
                                points=safeWalk(pc,player,approach)
                            end
                        end
                        local candidate={pin=pos,points=points,preferred=component.NameID:ToString()==step.door}
                        best=Route.betterDoor(player,best,candidate)
                    end
                end
            end
        end
    end
    return best
end

local compactPanel=false
local function plan(request,pc,zone,key,guest)
    local kind,step,livePin
    if guest then
        request=guest.request
        if not guest.owned and guest.node.kind=="pickup" then
            local origin=Route.vec(pc.Pawn:K2_GetActorLocation())
            for _,class in ipairs(guest.node.classes) do
                local p=pickup(zone,class,origin)
                if p and (not livePin or Route.dist(origin,p)<Route.dist(origin,livePin)) then livePin=p end
            end
        end
        if guest.owned then kind="owned"
        elseif livePin then kind,step="item",{name=guest.current}
        elseif guest.route and guest.route.nextKey then kind,step="door",guest.route
        elseif guest.node.kind~="pickup" or request.quest.verb=="对话" or request.quest.verb=="背包" then kind="action"
        elseif guest.route and guest.route.here then kind="nearby"
        else kind="search" end
    else
        kind,step=Route.step(request,zone.ID,zone.NameID:ToString(),zone.Seed)
    end
    local questTitle=(request.quest and request.quest.title~="" and request.quest.title) or request.title
    local verb=(request.quest and request.quest.verb~="" and request.quest.verb) or "拾取"
    local summary=(request.quest and request.quest.summary~="" and request.quest.summary) or nil
    local frame={
        title=request.title.."  ·  "..request.mode,
        questTitle=questTitle,
        targetTitle=request.title,
        mode=request.mode,
        status=kind,
        points={},
        info="目标区域  "..request.goal,
        tip=request.hint,
        warns=request.warns or {},
        stages=request.stages or {},
        steps=request.hints or {},
        stepIndex=1,
        compactMode=compactPanel,
        showSteps=false
    }
    if guest then
        frame.guestIndex=guest.index
        frame.guestCount=guest.count
        frame.guestKnown=guest.known and not guest.owned
        frame.showSteps=true
        if kind~="door" and kind~="item" then
            local area=guest.node.zh
            if kind=="owned" then
                frame.actionHeadline="联机背包已有「"..request.title.."」"
                frame.actionDetail="可切换到指定步骤或取消追踪。"
            elseif kind=="action" then
                frame.actionHeadline=verb.."「"..request.title.."」"..(area~="" and (" · "..area) or "")
                frame.actionDetail=summary or "按下方说明完成操作，背包未同步时可在管理器中选择步骤。"
            elseif kind=="nearby" then
                frame.actionHeadline="已在「"..guest.current.."」 · 找"..request.title
                frame.actionDetail="附近尚未看到物品。请检查生成条件，或确认队友是否已拾取。"
            else
                frame.actionHeadline="寻找「"..request.title.."」"..(area~="" and (" · "..area) or "")
                frame.actionDetail="本区未见实物，未确认过图路线。换区后自动重查。"
            end
            return frame
        end
    end
    if kind=="puzzle" then
        frame.actionHeadline="解谜："..request.title.."（"..request.goal.."）"
        frame.actionDetail=summary or request.hint
        frame.showSteps=true
        return frame
    end
    if kind=="world" then
        frame.compact="世界不符，请核对角色或模式"
        frame.info="当前世界不匹配，已隐藏旧标记"
        frame.tip="请在管理器中核对角色和模式"
        frame.actionHeadline="世界不符：请核对角色或战役/冒险模式"
        frame.actionDetail="当前所在世界与追踪目标不一致，已隐藏地图标记"
        return frame
    end
    if kind=="travel" then
        frame.compact="先前往  "..Route.short(request.start,8)
        frame.info="先前往  "..request.start
        frame.tip="在世界之石传送，再打开地图查看下一段"
        frame.actionHeadline="传送：在世界之石前往「"..request.start.."」"
        frame.actionDetail="最终目标位置："..request.goal.."（传送后自动切换过图指引）"
        frame.entranceTip=request.entrance
        return frame
    end
    local player=Route.vec(pc.Pawn:K2_GetActorLocation())
    frame.origin=player
    local points
    if kind=="door" then
        frame.info=step.kind.."入口  "..step.nextName
        frame.tip=step.path
        frame.routeChain=step.path
        frame.entranceTip=request.entrance
        local choice=door(pc,zone,step,player)
        frame.label=step.nextName
        if not choice then
            frame.status="missing"
            frame.compact="前往  "..Route.short(step.nextName,8)
            frame.actionHeadline="过图：前往「"..step.nextName.."」（入口尚未加载）"
            frame.actionDetail="过图路线："..step.path
            return frame
        end
        frame.pin,points=choice.pin,choice.points
    else
        frame.status="area"
        frame.showSteps=true
        frame.compact="已到达  "..Route.short(step.name,8)
        frame.info="已到"..step.name.."  ·  请按提示查找"
        frame.actionHeadline=summary and (verb.."："..summary) or (verb.."「"..request.title.."」（已在"..step.name.."）")
        frame.actionDetail="已抵达目标区域「"..step.name.."」，请按下方步骤完成"
        if kind~="item" then return frame end
        frame.pin=livePin or pickup(zone,request.item,player)
        frame.compact=request.item=="Ring_RallyBand" and "树根回跳木架找杰克" or Route.short(request.hint,12)
        if not frame.pin then return frame end
        frame.info="地面物品  "..step.name
        frame.label=request.title
        points=safeWalk(pc,player,frame.pin)
    end
    frame.shortName=frame.label
    local dz=(frame.pin.Z-player.Z)/100
    local distance=math.floor(Route.dist(player,frame.pin)/100+0.5)
    local distText=Route.distanceText(player,frame.pin)
    frame.label=Route.short(frame.label,10).."  "..distance.."m"
    if math.abs(dz)>=1.8 then frame.label=frame.label..(dz>0 and "  高" or "  低")..math.floor(math.abs(dz)+.5).."m" end
    if #points>=2 then
        frame.points=points
        frame.status=kind
        frame.info=frame.info.."  ·  沿蓝线前往金色标记"
        if kind=="door" then
            frame.actionHeadline="过图：沿蓝线穿"..step.kind.."门进「"..step.nextName.."」 · "..distText
            frame.actionDetail="过图路线："..step.path
        else
            frame.actionHeadline=verb.."「"..request.title.."」 · "..distText.."（沿蓝线前往）"
            frame.actionDetail="已在「"..step.name.."」，沿小地图蓝线直达金标"
        end
    else
        -- Keep the real loot pin for pickup detection, even when the next step
        -- is a ladder. An unreachable path must never look like a way through a wall.
        if distance>=2 then frame.via=detour(key,pc,zone,player,frame.pin) end
        if frame.via then
            frame.points=frame.via.points
            frame.status=kind.."_partial"
            frame.info=frame.via.action.."  ·  蓝标是梯子，金标是目标"
            local viaMeters=math.floor(Route.dist(player,frame.via.entry)/100+0.5)
            if kind=="door" then
                frame.actionHeadline=frame.via.action.."（蓝标 "..viaMeters.."m）→ 进「"..step.nextName.."」 · "..distText
                frame.actionDetail="先爬蓝标梯子换层 · 过图路线："..step.path
            else
                frame.actionHeadline=frame.via.action.."（蓝标 "..viaMeters.."m）→ "..verb.."「"..request.title.."」 · "..distText
                frame.actionDetail="蓝标为可通行梯子，换层后自动重算到金标的蓝线"
            end
        else
            frame.status=kind.."_pin"
            frame.info="仅标位置  ·  请找楼梯、暗门或落差入口"
            if kind=="door" then
                frame.actionHeadline="过图：向金标找"..step.kind.."门进「"..step.nextName.."」 · "..distText
                frame.actionDetail="过图路线："..step.path.."（蓝线中断，留意楼梯或暗道）"
            else
                frame.actionHeadline="仅定位·"..verb.."「"..request.title.."」 · "..distText
                frame.actionDetail="金标已定位但无法直走，请按下方走法绕行/找梯子/假墙"
            end
        end
    end
    return frame
end

local request,frame,lastPlan,lastKey=nil,nil,0,""
local ticks=0
local pc
local finished,seenSession,missingSince
local hintIndex=1
local function applyHint()
    if not frame or not request or not frame.canHint then return end
    if request.guest then
        if not frame.steps or #frame.steps==0 then return end
        if hintIndex>#frame.steps then hintIndex=1 end
        frame.stepIndex=hintIndex
        frame.showSteps=true
        return
    end
    if #request.hints==0 then return end
    if hintIndex>#request.hints then hintIndex=1 end
    local step=request.hints[hintIndex]
    local index=hintIndex.."/"..#request.hints
    frame.stepIndex=hintIndex
    frame.showSteps=true
    frame.hintLine=index.."  "..step.short
    frame.tip=step.text
    local action=frame.via and frame.via.action or frame.status=="item_pin" and "仅标位置" or "提示"
    frame.info=action.."  "..index.."   F8 下一步  ·  "..step.short
    if not frame.pin then
        frame.compact=Route.short(request.title,11)
        frame.status="puzzle"
    end
end
-- The keybind changes only a Lua cursor; all widget work happens on the game thread.
if RegisterKeyBind and Key then
    if Key.F8 then
        RegisterKeyBind(Key.F8,function()
            if request and frame and frame.canHint and #frame.steps>0 then
                hintIndex=hintIndex%#frame.steps+1
                applyHint()
            end
        end)
    end
    if Key.F7 then
        RegisterKeyBind(Key.F7,function()
            compactPanel=not compactPanel
            if frame then frame.compactMode=compactPanel end
        end)
    end
end
local function wasFinished(session)
    local f=io.open(dir.."status.tsv","rb")
    if not f then return false end
    local data=f:read(256)
    f:close()
    return data and data:find("\t"..session.."\tcollected\n",1,true)~=nil
end
local function clear()
    if frame then View.clear() end
    frame,lastKey,ladderCache=nil,"",nil
    Guest.reset()
    Walk.reset()
    guestStep,missingSince=0,nil
    pc=nil
end

local function tick()
    if not request then clear(); return end
    if not valid(pc) then
        for _,controller in ipairs(FindAllOf("RemnantPlayerController") or {}) do
            if valid(controller) and controller:IsLocalController() then pc=controller; break end
        end
    end
    if not valid(pc) or not valid(pc.Pawn) then clear(); report(request,"ready"); return end
    local manager=StaticFindObject("/Script/GunfireRuntime.Default__ExplorableMinimapManager")
    if not valid(manager) then clear(); report(request,"unsupported"); return end
    local mm=manager:GetExplorableMinimapManager(pc)
    if not valid(mm) then clear(); report(request,"ready"); return end
    local full=mm:IsFullscreenMinimapActive()
    if not full and not mm:IsMinimapEnabled() then clear(); report(request,"ready"); return end
    local model=mm:GetExplorableMinimapModel()
    local zone=pc:GetCurrentZone()
    if not valid(model) or not valid(zone) then clear(); report(request,"ready"); return end
    if seenSession~=request.session then
        seenSession=request.session
        finished=not request.guest and wasFinished(request.session)
        guestStep=0
        Guest.reset()
        hintIndex=1
        missingSince=nil
        if finished then View.reset(model) end
    end
    if finished then clear(); report(request,"collected"); return end
    local key=request.session..":"..zone.ID..":"..zone.Seed..":"..zone.NameID:ToString()
    local player=Route.vec(pc.Pawn:K2_GetActorLocation())
    ticks=ticks+1
    -- Reproject the line every frame as the camera turns. Only ask for a new path
    -- after meaningful movement or a periodic refresh of the target actor.
    local moved=frame and frame.pin and frame.origin and ticks>=8 and Route.dist(frame.origin,player)>125
    if key~=lastKey or os.time()-lastPlan>=2 or not frame or moved or (missingSince and ticks>=12) then
        local guest=request.guest and Guest.resolve(request,pc,zone,key) or nil
        if guest and guestStep~=guest.index then
            hintIndex,guestStep,ladderCache=1,guest.index,nil
            Walk.reset()
        end
        local nextFrame=plan(request,pc,zone,key,guest)
        if guest then
            -- An unloaded actor or a pickup by a teammate is not proof that
            -- we own it. Only acknowledge a matching live inventory entry.
            missingSince=nil
            if guest.owned and key==lastKey and frame and frame.guestIndex==guest.index
                and (frame.status=="acquired" or frame.guestKnown or (frame.pin and frame.status:match("^item"))) then
                nextFrame.status="acquired"
            end
        elseif key==lastKey and frame and frame.pin and frame.status:match("^item") and
            nextFrame.status=="area" and Route.inPickupRange(player,frame.pin) then
            missingSince=os.time()
        elseif key~=lastKey or nextFrame.status~="area" then
            missingSince=nil
        end
        if missingSince and ticks>=12 and frame and not frame.pin then
            finished=true; clear(); report(request,"collected"); return
        end
        frame=nextFrame
        frame.canHint=(guest or frame.status=="area" or frame.status=="puzzle" or frame.status:match("^item")) and #frame.steps>0
        applyHint()
        lastKey,lastPlan,ticks=key,os.time(),0
    end
    if missingSince then View.clear(); return end
    if request.guest and frame.pin and (frame.status=="item_pin" or frame.status=="door_pin") then
        local points=Walk.update(key..":"..guestStep,player,frame.pin,pc.Pawn)
        if points and Route.walkable(points,player,frame.pin) then
            frame.points=points
            frame.status=frame.status=="door_pin" and "door_local" or "item_local"
            frame.actionHeadline="本机估算 · "..frame.shortName.." · "..Route.distanceText(player,frame.pin)
            frame.actionDetail="蓝线按附近地形估算。遇到锁门、跳跃或机关，请按提示绕行。"
        end
    end
    frame.compactMode=compactPanel
    local status
    if full then status=View.draw(model,mm.CameraSceneComponent,frame)
    else status=View.mini(model,mm.CameraSceneComponent,frame,player) end
    report(request,status)
end

local lastError,delay="",0
local function update()
    local ok,err=pcall(tick)
    if not ok then
        pcall(clear)
        if request then report(request,"error") end
        if tostring(err)~=lastError then print("[RSGMapLink] "..tostring(err).."\n"); lastError=tostring(err) end
        delay=os.time()+3
    end
end
LoopInGameThreadWithDelay(500,function()
    local ok,data=pcall(read)
    request=ok and data or nil
    if not request or not frame then
        if not request or os.time()>=delay then update() end
    end
end)
LoopInGameThreadWithDelay(33,function()
    if request and frame and os.time()>=delay then update() end
end)
print("[RSGMapLink] Listening for local targets (2.0.4-preview.3.1 MMO HUD + guest)\n")
