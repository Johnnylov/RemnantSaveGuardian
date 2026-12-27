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

local function door(zone,step)
    for _,component in ipairs(FindAllOf("ZoneLinkComponent") or {}) do
        if valid(component) and component.NameID:ToString()==step.door then
            local actor=component:GetOwner()
            local info=component:GetLinkInfo()
            if valid(actor) and zone:ContainsActor(actor) and not info.IsDisabled and
                info.ZoneID==zone.ID and info.DestinationZone:ToString()==step.nextKey then
                return position(actor)
            end
        end
    end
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

local function plan(request,pc,zone)
    local kind,step=Route.step(request,zone.ID,zone.NameID:ToString(),zone.Seed)
    local frame={title=request.title.."  ·  "..request.mode, status=kind,points={},
        info="目标区域  "..request.goal,tip=request.hint}
    if kind=="world" then
        frame.info="当前世界不匹配，已隐藏旧标记"
        frame.tip="请在管理器中核对角色和模式"
        return frame
    end
    if kind=="travel" then
        frame.info="先前往  "..request.start
        frame.tip="在世界之石传送，再打开地图查看下一段"
        return frame
    end
    local player=Route.vec(pc.Pawn:K2_GetActorLocation())
    if kind=="door" then
        frame.info=step.kind.."入口  "..step.nextName
        frame.tip=step.path
        frame.pin=door(zone,step)
        frame.label=step.nextName
        if not frame.pin then frame.status="missing"; return frame end
    else
        frame.status="area"
        frame.info="已到"..step.name.."  ·  请按提示查找"
        if kind~="item" then return frame end
        frame.pin=pickup(zone,request.item,player)
        if not frame.pin then return frame end
        frame.info="地面物品  "..request.goal
        frame.label=request.title
    end
    local dz=(frame.pin.Z-player.Z)/100
    local distance=math.floor(Route.dist(player,frame.pin)/100+0.5)
    frame.label=Route.short(frame.label,10).."  "..distance.."m"
    if math.abs(dz)>3 then frame.label=frame.label..(dz>0 and "  高" or "  低")..math.floor(math.abs(dz)+.5).."m" end
    local ok,points,partial=pcall(walk,pc,player,frame.pin)
    if ok and #points>=2 then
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
local pc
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
    if not valid(mm) or not mm:IsFullscreenMinimapActive() then clear(); report(request,"ready"); return end
    local model=mm:GetExplorableMinimapModel()
    local zone=pc:GetCurrentZone()
    if not valid(model) or not valid(zone) then clear(); report(request,"ready"); return end
    local key=request.session..":"..zone.ID..":"..zone.Seed
    if key~=lastKey or os.time()-lastPlan>=2 or not frame then
        frame=plan(request,pc,zone)
        lastKey,lastPlan=key,os.time()
    end
    local status=View.draw(model,mm.CameraSceneComponent,frame)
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
