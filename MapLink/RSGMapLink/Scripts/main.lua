-- RSGMapLink for Remnant II / UE4SS 4. All widget and navigation calls stay on the game thread.
local Route=require("RsgRoute")
local View=require("RsgView")
local dir=assert(os.getenv("LOCALAPPDATA")).."\\RemnantSaveGuardian\\MapLink\\"
local function valid(v) return v and v:IsValid() end
local function read()
    local f=io.open(dir.."target.tsv","rb")
    if not f then return end
    local s=f:read(131073)
    f:close()
    return Route.parse(s,os.time())
end

local previous,lastWrite="",0
local function report(request,status)
    local key=request.session..status
    local now=os.time()
    if previous==key and now-lastWrite<3 then return end
    local f=io.open(dir.."status.tsv","wb")
    if f then
        f:write("RSG1\t"..now.."\t"..request.session.."\t"..status.."\n")
        f:close()
    end
    if previous~=key then print("[RSGMapLink] "..status.."\n") end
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
    if not valid(path) then return {} end
    local points={}
    path.PathPoints:ForEach(function(i,v)
        if i>160 then return true end
        points[i]=Route.vec(v:get())
    end)
    if #points<2 or Route.dist(points[1],player)>350 then return {} end
    local gap=Route.dist(points[#points],goal)
    local partial=path:IsPartial() or gap>220 or #points<#path.PathPoints
    if partial and gap>=Route.dist(player,goal) then return {} end
    return points,partial
end

local function safeWalk(pc,player,goal)
    local ok,points,partial=pcall(walk,pc,player,goal)
    if ok then return points,partial end
    return {}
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
                        local points,partial=safeWalk(pc,player,pos)
                        local gap=Route.dist(player,pos)
                        if (partial or #points<2) and gap>230 then
                            local spawn=component:GetSpawnPoint()
                            local approach=valid(spawn) and position(spawn)
                            if approach and Route.dist(approach,pos)<600 then
                                local alt,short=safeWalk(pc,player,approach)
                                if #alt>=2 and (not short or #points<2) then points,partial=alt,short end
                            end
                        end
                        local candidate={pin=pos,points=points,partial=partial,preferred=component.NameID:ToString()==step.door}
                        best=Route.betterDoor(player,best,candidate)
                    end
                end
            end
        end
    end
    return best
end

local function plan(request,pc,zone)
    local kind,step=Route.step(request,zone.ID,zone.NameID:ToString(),zone.Seed)
    local frame={title=request.title.."  ·  "..request.mode, status=kind,points={},
        info="目标区域  "..request.goal,tip=request.hint}
    if kind=="puzzle" then return frame end
    if kind=="world" then
        frame.compact="世界不符，请核对角色或模式"
        frame.info="当前世界不匹配，已隐藏旧标记"
        frame.tip="请在管理器中核对角色和模式"
        return frame
    end
    if kind=="travel" then
        frame.compact="先前往  "..Route.short(request.start,8)
        frame.info="先前往  "..request.start
        frame.tip="在世界之石传送，再打开地图查看下一段"
        return frame
    end
    local player=Route.vec(pc.Pawn:K2_GetActorLocation())
    frame.origin=player
    local points,partial
    if kind=="door" then
        frame.info=step.kind.."入口  "..step.nextName
        frame.tip=step.path
        local choice=door(pc,zone,step,player)
        frame.label=step.nextName
        if not choice then
            frame.status="missing"
            frame.compact="前往  "..Route.short(step.nextName,8)
            return frame
        end
        frame.pin,points,partial=choice.pin,choice.points,choice.partial
    else
        frame.status="area"
        frame.compact="已到达  "..Route.short(step.name,8)
        frame.info="已到"..step.name.."  ·  请按提示查找"
        if kind~="item" then return frame end
        frame.pin=pickup(zone,request.item,player)
        frame.compact=request.item=="Ring_RallyBand" and "树根回跳木架找杰克" or Route.short(request.hint,12)
        if not frame.pin then return frame end
        frame.info="地面物品  "..request.goal
        frame.label=request.title
        points,partial=safeWalk(pc,player,frame.pin)
    end
    frame.shortName=frame.label
    local dz=(frame.pin.Z-player.Z)/100
    local distance=math.floor(Route.dist(player,frame.pin)/100+0.5)
    frame.label=Route.short(frame.label,10).."  "..distance.."m"
    if math.abs(dz)>3 then frame.label=frame.label..(dz>0 and "  高" or "  低")..math.floor(math.abs(dz)+.5).."m" end
    if #points>=2 then
        frame.points,frame.partial=points,partial
        frame.status=kind..(partial and "_partial" or "")
        frame.info=frame.info..(partial and "  ·  蓝线只到可行路段尽头" or "  ·  沿蓝线前往金色标记")
    else
        frame.status=kind.."_pin"
        frame.info=frame.info.."  ·  金标指示位置，暂无步行路线"
    end
    return frame
end

local request,frame,lastPlan,lastKey=nil,nil,0,""
local ticks=0
local pc
local finished,seenSession,missingSince
local hintIndex=1
local function applyHint()
    if not frame or not request or #request.hints==0 or not frame.canHint then return end
    if hintIndex>#request.hints then hintIndex=1 end
    local step=request.hints[hintIndex]
    local index=hintIndex.."/"..#request.hints
    frame.hintLine=index.."  "..step.short
    frame.tip=step.text
    frame.info="解谜 "..index.."  ·  "..step.short.."   F8 下一步"
    if not frame.pin then
        frame.compact=Route.short(request.title,11)
        frame.status="puzzle"
    end
end
-- The keybind changes only a Lua cursor; all widget work happens on the game thread.
if RegisterKeyBind and Key and Key.F8 then
    RegisterKeyBind(Key.F8,function()
        if request and frame and frame.canHint and #request.hints>0 then
            hintIndex=hintIndex%#request.hints+1
            applyHint()
        end
    end)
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
    frame,lastKey=nil,""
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
        finished=wasFinished(request.session)
        hintIndex=1
        missingSince=nil
        if finished then View.reset(model) end
    end
    if finished then clear(); report(request,"collected"); return end
    local key=request.session..":"..zone.ID..":"..zone.Seed
    local player=Route.vec(pc.Pawn:K2_GetActorLocation())
    ticks=ticks+1
    -- Reproject the line every frame as the camera turns. Only ask for a new path
    -- after meaningful movement or a periodic refresh of the target actor.
    local moved=frame and frame.pin and frame.origin and ticks>=8 and Route.dist(frame.origin,player)>125
    if key~=lastKey or os.time()-lastPlan>=2 or not frame or moved or (missingSince and ticks>=12) then
        local nextFrame=plan(request,pc,zone)
        if key==lastKey and frame and frame.pin and frame.status:match("^item") and
            nextFrame.status=="area" and Route.dist(frame.pin,player)<750 then
            missingSince=os.time()
        elseif key~=lastKey or nextFrame.status~="area" then
            missingSince=nil
        end
        if missingSince and ticks>=12 and frame and not frame.pin then
            finished=true; clear(); report(request,"collected"); return
        end
        frame=nextFrame
        frame.canHint=(frame.status=="area" or frame.status=="puzzle" or frame.status:match("^item")) and #request.hints>0
        applyHint()
        lastKey,lastPlan,ticks=key,os.time(),0
    end
    if missingSince then View.clear(); return end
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
print("[RSGMapLink] Listening for local targets\n")
