-- Execute the actual mod against a small, offline game/UI adapter. No game or save is needed.
package.path="MapLink/RSGMapLink/Scripts/?.lua;"..package.path
local now,full,found,playerY=600,false,true,0
local zoneId,seed=1,-200
local session=string.rep("a",32)
local function target()
    return "RSG1\t"..now.."\t"..session.."\ntarget\t3\tRing_Test\t戒指\t目的地\t战役\t入口\t测试\n"..
       "quest\t终极戒指\t拾取\t在目的地拾取戒指\n"..
       "warn\t切勿提前交任务，保留道具。\n"..
       "stage\tactive\t1\t拾取「戒指」\t目的地\n"..
       "stage\ttodo\t2\t交付换取「终极戒指」\t红王座\n"..
       "entrance\t先过主线门再找右侧支线。\n"..
       "zone\t3\tK3\t123\t目的地\t\t\t\t\t\t目的地\nzone\t1\tK1\t-200\t入口\tGate\t3\tK3\t目的地\t主线\t入口 → 目的地\nend\n"
end
local req,ack=target(),""
local timers,advance,toggleCompact={}
local function yes()return true end
local function noop()end
local function obj(o) o.IsValid=yes; return o end
local function name(s)return {ToString=function()return s end}end
local playerZ,enabled,blocked,stairs=1,false,false,false
local function point(y,z)return {X=1000,Y=y,Z=z or 1} end
local player=obj{K2_GetActorLocation=function()return point(playerY,playerZ)end}
local pc=obj{IsLocalController=yes,Pawn=player,GetCurrentZone=function()
    return obj{ID=zoneId,Seed=seed,NameID=name("K"..zoneId),ContainsActor=yes}
end}
local function actor(y) return obj{IsA=yes,bOnGround=true,K2_GetActorLocation=function()return point(y)end} end
local item=actor(600)
local ladder=obj{GetOwner=function()return obj{GetTransform=function()return 1 end}end,
    Link=obj{IsLinkEnabled=function()return enabled end,LinkRelativeStart=point(500),
        LinkRelativeEnd=point(500,451),LinkDirection=1}}
local function gate(id,y)
    return obj{NameID=name(id),GetOwner=function()return actor(y)end,
        GetLinkInfo=function()return {IsDisabled=false,ZoneID=1,DestinationZone=name("K3")}end,GetSpawnPoint=noop}
end
local function makeSlot()
    local s=obj{pos={X=0,Y=0},size={X=0,Y=0},align={X=0,Y=0},
        anchors={Minimum={X=0,Y=0},Maximum={X=0,Y=0}},
        IsA=function(_,cls) return cls=="/Script/UMG.CanvasPanelSlot" end}
    function s:SetPosition(p) self.pos=p end
    function s:GetPosition() return self.pos end
    function s:SetSize(sz) self.size=sz end
    function s:GetSize() return self.size end
    function s:SetAlignment(a) self.align=a end
    function s:GetAlignment() return self.align end
    function s:SetAnchors(a) self.anchors=a end
    function s:GetAnchors() return self.anchors end
    s.SetZOrder,s.SetAutoSize,s.SetHorizontalAlignment,s.SetVerticalAlignment,s.SetPadding=noop,noop,noop,noop,noop
    return s
end
local function panel(id,className)
    local v=obj{children={},GetFullName=function()return id end,IsVisible=yes,
        IsA=function(_,cls)
            if not className then return true end
            return cls==className
        end}
    function v:GetChildAt(i)return self.children[i+1] end
    function v:GetChildrenCount()return #self.children end
    function v:AddChildToCanvas(widget)
        self.children[#self.children+1]=widget
        widget.parent=self
        local s=makeSlot()
        widget.Slot=s
        return s
    end
    v.AddChildToOverlay=v.AddChildToCanvas
    function v:GetParent()return self.parent end
    function v:RemoveFromParent()
        if self.parent then
            for i,c in ipairs(self.parent.children) do if c==self then table.remove(self.parent.children,i);break end end
        end
        self.parent=nil
    end
    return v
end
local hudRoot=panel("HUDRoot","/Script/UMG.CanvasPanel")
local mini,big=panel("HUD","/Script/UMG.Overlay"),panel("full","/Script/UMG.CanvasPanel")
local holderSlot=makeSlot()
holderSlot:SetAnchors({Minimum={X=1,Y=0},Maximum={X=1,Y=0}})
holderSlot:SetAlignment({X=1,Y=0})
holderSlot:SetPosition({X=-24,Y=24})
holderSlot:SetSize({X=260,Y=260})
local holder=obj{IsVisible=yes,MiniMapSize=obj{GetDesiredSize=function()return {X=260,Y=260}end},
    ExplorableMinimapOverview=obj{IsVisible=yes,GetParent=function()return mini end,
        Slot=obj{Padding={Left=8,Right=8,Top=8,Bottom=8}}},
    GetParent=function()return hudRoot end,
    Slot=holderSlot}
local model=obj{FullScreenOverlayWidget=obj{Overlay=big},FullMapSize={X=2560,Y=1440},
  ModelScale={X=1,Y=1,Z=1},K2_GetActorLocation=function()return {X=0,Y=0,Z=0}end}
local camera=obj{ProjectionType=0,FOVAngle=90,GetFName=function()return name("SceneCaptureComponentOverview")end,
    K2_GetComponentLocation=function()return {X=0,Y=playerY,Z=1} end,
    K2_GetComponentRotation=function()return {Pitch=0,Yaw=0,Roll=0} end}
local mm=obj{IsFullscreenMinimapActive=function()return full end,IsMinimapEnabled=yes,CameraSceneComponent=camera,
    GetExplorableMinimapModel=function()return model end}
function StaticFindObject(id)
    if id:find("KismetMathLibrary") then
        return obj{TransformLocation=function(_,transform,position) assert(transform==1);return position end}
    end
    if id:find("NavigationSystem") then
        return obj{FindPathToLocationSynchronously=function(_,_,origin,goal)
            local pts={1,2,3}
            local endpoint=stairs and point(goal.Y,origin.Z) or goal
            pts.ForEach=function(_,cb)
                for i,v in ipairs({origin,point((origin.Y+goal.Y)/2,origin.Z),endpoint})do cb(i,{get=function()return v end}) end
            end
            return obj{PathPoints=pts,IsPartial=function()return goal.Y<0 or (blocked and origin.Z==451) end}
        end}
    end
    return obj{GetExplorableMinimapManager=function()return mm end}
end
function FindAllOf(id)
    if id=="RemnantPlayerController" then return {pc} end
    if id=="Ring_Test_C" then return found and {item} or {} end
    if id=="LadderCacheComponent" then return stairs and {ladder} or {} end
    if id=="ZoneLinkComponent" then return {gate("Gate",-900),gate("Exit",1500)} end
    if id=="Widget_HUD_Minimap_Holder_C" then return {holder} end
    if id=="Widget_HUD_C" then return {} end
    error(id)
end
function FText(s)return name(s)end
function StaticConstructObject()
    local widget=panel("child")
    widget.Font={}
    function widget:SetVisibility(v)self.hidden=v==1 end
    for _,k in ipairs({"SetFont","SetShadowOffset","SetShadowColorAndOpacity",
        "SetRenderTransformAngle","SetColorAndOpacity","SetClipping"}) do widget[k]=noop end
    function widget:SetToolTipText(s)self.ToolTipText=s end
    function widget:SetText(s)self.value=s:ToString() end
    return widget
end
function LoopInGameThreadWithDelay(ms,fn)timers[ms]=fn end
Key={F7=118,F8=119}
function RegisterKeyBind(k,f)
    if k==119 then advance=f
    elseif k==118 then toggleCompact=f
    else error("unexpected key "..tostring(k)) end
end
os.time=function()return now end
os.getenv=function()return "fake" end
io.open=function(path)return {read=function()if path:find("status.tsv",1,true) then return ack else return req end end,
    write=function(_,r)ack=r end,close=noop} end
dofile("MapLink/RSGMapLink/Scripts/main.lua")
local function update(expect)
    now=now+2
    timers[500]()
    for _=1,15 do timers[33]() end
    if expect then assert(ack:find("\t"..expect.."\n",1,true),ack) end
end
local function displays(container,substring)
    for _,root in ipairs(container.children) do
        for _,v in ipairs(root.children) do
            if not v.hidden and v.value and v.value:find(substring,1,true) then return true end
        end
    end
    return false
end

-- 1. Door navigation: minimap stays clean (only 1 route canvas), MMO quest panel mounts below top-right minimap on hudRoot
update("door")
assert(#mini.children==1 and #hudRoot.children==1 and #big.children==0)
local qSlot=hudRoot.children[1].Slot
assert(qSlot.anchors.Minimum.X==1 and qSlot.align.X==1 and qSlot.pos.X==-24 and qSlot.pos.Y==294 and qSlot.size.X==372)
assert(displays(hudRoot,"终极戒指") and displays(hudRoot,"目的地") and displays(hudRoot,"切勿提前交任务"))
assert(displays(hudRoot,"红王座") and displays(hudRoot,"入口提示"))

-- 2. F7 toggles compact combat mode (hides stages/entrance tip while keeping title, warning & current action)
toggleCompact(); update("door")
assert(displays(hudRoot,"[F7展开]") and displays(hudRoot,"切勿提前交任务") and not displays(hudRoot,"任务进度"))
toggleCompact(); update("door")
assert(displays(hudRoot,"[F7收起]") and displays(hudRoot,"任务进度"))

-- 3. Fullscreen map hides HUD quest tracker and renders MMO panel on fullscreen overlay
full=true; update("door")
assert(#mini.children==0 and #hudRoot.children==0 and #big.children==1 and displays(big,"终极戒指"))

-- 4. Entering target zone & picking up item
zoneId,seed=3,123; update("item"); assert(displays(big,"戒指"))
full=false; playerY=550; update("item"); assert(#hudRoot.children==1 and displays(hudRoot,"戒指"))
found=false; update("collected"); assert(#mini.children==0 and #hudRoot.children==0 and #big.children==0)
full=true; update("collected"); assert(#big.children==0)

-- 5. Area and world mismatch
session=string.rep("b",32); req=target(); update("area"); assert(#big.children==1)
seed=124; update("world")

-- 6. Puzzle hints: full instructions shown right below minimap without truncation, F8 advances cursor
req="RSG1\t"..now.."\t"..string.rep("c",32).."\ntarget\t0\t\t保险箱\t13号\t仅提示\t\t看手电筒\n"..
    "hint\t找箱子\t到办公室找箱子\nhint\t输入0415\t输入数字开箱\nend\n"
full=false; update("puzzle")
assert(displays(hudRoot,"到办公室找箱子") and displays(hudRoot,"输入数字开箱") and displays(hudRoot,"▶ 1."))
advance(); update("puzzle")
assert(displays(hudRoot,"✔ 1.") and displays(hudRoot,"▶ 2."))
full=true; update("puzzle"); assert(displays(big,"▶ 2."))
advance(); update("puzzle"); assert(displays(big,"▶ 1."))

-- 7. Stale request cleans up everything
now=now+20; update(); assert(#big.children==0 and #mini.children==0 and #hudRoot.children==0)

-- 8. Ladder & wrong-floor protection + pickup range check
session=string.rep("d",32)
stairs,seed,full,found,playerY=true,123,false,true,0
item.K2_GetActorLocation=function()return point(1000,451)end
local function stairUpdate(expected)
    req=target():gsub("zone\t3","hint\t找墙洞\t穿过墙洞再上梯\nzone\t3",1)
    update(expected)
end
stairUpdate("item_pin"); assert(displays(hudRoot,"仅定位") and displays(hudRoot,"穿过墙洞再上梯"))
enabled,blocked=true,true
stairUpdate("item_pin"); assert(not displays(hudRoot,"先上梯"))
blocked=false
stairUpdate("item_partial"); assert(displays(hudRoot,"先上梯") and displays(hudRoot,"穿过墙洞再上梯"))
full=true
stairUpdate("item_partial"); assert(displays(big,"先上梯") and displays(big,"穿过墙洞再上梯"))
playerY=500
stairUpdate("item_partial")
found=false
stairUpdate("puzzle") -- Only hints remain. Disappearance at the ladder is not a pickup.
found,playerZ,full=true,451,false
stairUpdate("item"); assert(displays(hudRoot,"戒指") and not displays(hudRoot,"先上梯"))
playerY,found=950,false
stairUpdate("collected"); assert(#mini.children==0 and #hudRoot.children==0)
print("MapLink simulated MMO HUD anchor, F7 compact toggle, F8 step progress, map handover, duplicate exits, pickup, stale session OK.")
print("MapLink simulated wrong-floor pin, disabled ladder, blocked exit, ascent and real pickup OK.")
