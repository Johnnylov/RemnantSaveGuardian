local Route=require("RsgRoute")
local View={}
local canvas,images,labels
local used,printed,screenW,screenH
local ink={R=0.008,G=0.014,B=0.026,A=0.93}
local cyan={R=0.08,G=0.93,B=1.0,A=1.0}
local gold={R=1.0,G=0.64,B=0.046,A=1.0}
local white={R=1.0,G=0.98,B=0.94,A=1.0}
local function valid(x) return x and x:IsValid() end
local function create(kind, outer)
    local widget=StaticConstructObject(StaticFindObject("/Script/UMG."..kind),outer)
    assert(valid(widget),kind.." creation failed")
    widget:SetVisibility(3) -- HitTestInvisible. The map keeps all mouse/gamepad input.
    return widget
end
local function place(parent,child,x,y,w,h,z)
    local slot=parent:AddChildToCanvas(child)
    slot:SetPosition({X=x,Y=y})
    slot:SetSize({X=w,Y=h})
    slot:SetZOrder(z)
    return slot
end

function View.clear()
    if valid(canvas) then canvas:RemoveFromParent() end
    canvas,images,labels=nil,nil,nil
end

local function prune(overlay)
    if not valid(overlay) then return end
    -- Recover a panel left by a development-time mod reload, without changing any native icon.
    for i=overlay:GetChildrenCount()-1,0,-1 do
        local v=overlay:GetChildAt(i)
        if valid(v) and v:IsA("/Script/UMG.CanvasPanel") and v.ToolTipText:ToString()=="RSGMapLink" then
            v:RemoveFromParent()
        end
    end
end

local function setup(overlay,w,h,padding)
    if valid(canvas) and valid(canvas:GetParent()) and canvas:GetParent():GetFullName()==overlay:GetFullName() and screenW==w and screenH==h then return end
    View.clear()
    prune(overlay)
    screenW,screenH=w,h
    canvas=create("CanvasPanel",overlay)
    canvas:SetToolTipText(FText("RSGMapLink"))
    if padding then
        local slot=overlay:AddChildToOverlay(canvas)
        slot:SetHorizontalAlignment(0)
        slot:SetVerticalAlignment(0)
        slot:SetPadding(padding)
    else
        place(overlay,canvas,0,0,w,h,200)
    end
    images,labels={},{}
end

local function rect(x,y,w,h,angle,c,z)
    used=used+1
    local e=images[used]
    if not e then
        local image=create("Image",canvas)
        e={v=image,slot=place(canvas,image,x-w/2,y-h/2,w,h,z)}
        images[used]=e
    end
    if e.hide then e.v:SetVisibility(3); e.hide=false end
    if e.c~=c then e.v:SetColorAndOpacity(c); e.c=c end
    if e.z~=z then e.slot:SetZOrder(z); e.z=z end
    if e.angle~=angle then e.v:SetRenderTransformAngle(angle); e.angle=angle end
    if e.w~=w or e.h~=h then e.slot:SetSize({X=w,Y=h}); e.w,e.h=w,h end
    if e.x~=x-w/2 or e.y~=y-h/2 then
        e.x,e.y=x-w/2,y-h/2
        e.slot:SetPosition({X=e.x,Y=e.y})
    end
end

local function text(s,x,y,size,color)
    printed=printed+1
    local e=labels[printed]
    if not e then
        local label=create("TextBlock",canvas)
        local slot=place(canvas,label,x,y,1,1,8)
        slot:SetAutoSize(true)
        label:SetShadowOffset({X=2,Y=2})
        label:SetShadowColorAndOpacity(ink)
        e={v=label,slot=slot}
        labels[printed]=e
    end
    if e.hide then e.v:SetVisibility(3); e.hide=false end
    if e.size~=size then
        local font=e.v.Font
        font.Size=size
        e.v:SetFont(font)
        e.size=size
    end
    if e.c~=color then e.v:SetColorAndOpacity({SpecifiedColor=color,ColorUseRule=0}); e.c=color end
    if e.s~=s then e.v:SetText(FText(s)); e.s=s end
    if e.x~=x or e.y~=y then e.slot:SetPosition({X=x,Y=y}); e.x,e.y=x,y end
end

local function hide(pool,from)
    for i=from+1,#pool do
        local e=pool[i]
        if not e.hide then e.v:SetVisibility(1); e.hide=true end
    end
end

local function line(x,y,b,c,w,h,mini)
    local inset,top,bottom=mini and 4 or 0,mini and 24 or 0,mini and 26 or 0
    local x1,y1,x2,y2=Route.clip(x-inset,y-top,b-inset,c-top,w-inset*2,h-top-bottom)
    if not x1 then return end
    local dx,dy=x2-x1,y2-y1
    local length=math.sqrt(dx*dx+dy*dy)
    if length<0.25 then return end
    local angle=math.deg(math.atan(dy,dx))
    local midX,midY=inset+(x1+x2)/2,top+(y1+y2)/2
    rect(midX,midY,length+(mini and 2 or 4),mini and 4.6 or 9,angle,ink,0)
    rect(midX,midY,length+(mini and 1 or 2),mini and 2.6 or 5,angle,cyan,1)
end

local holder
local function hud()
    if valid(holder) and holder:IsVisible() and valid(holder.ExplorableMinimapOverview) then return holder end
    holder=nil
    for _,candidate in ipairs(FindAllOf("Widget_HUD_Minimap_Holder_C") or {}) do
        if valid(candidate) and candidate:IsVisible() and valid(candidate.ExplorableMinimapOverview) and
            valid(candidate.MiniMapSize) then
            holder=candidate
            return holder
        end
    end
end

function View.reset(model)
    View.clear()
    local widget=hud()
    if widget then prune(widget.ExplorableMinimapOverview:GetParent()) end
    if valid(model) and valid(model.FullScreenOverlayWidget) then prune(model.FullScreenOverlayWidget.Overlay) end
end

function View.mini(model,camera,frame,player)
    local widget=hud()
    if not widget or not valid(camera) or camera.ProjectionType~=0 or camera.FOVAngle<=0 or
        camera.FOVAngle>=179 or camera:GetFName():ToString()~="SceneCaptureComponentOverview" then
        View.clear(); return "ready"
    end
    local map=widget.ExplorableMinimapOverview
    local parent=map:GetParent()
    if not valid(parent) or not parent:IsA("/Script/UMG.Overlay") or not map:IsVisible() or not valid(map.Slot) then
        View.clear(); return "ready"
    end
    -- Inherit the native map's padding, HUD scaling and visibility. No desktop coordinates.
    local pad=map.Slot.Padding
    local size=widget.MiniMapSize:GetDesiredSize()
    local w,h=size.X-pad.Left-pad.Right,size.Y-pad.Top-pad.Bottom
    if w<115 or h<115 then View.clear(); return "ready" end
    setup(parent,w,h,pad)
    used,printed=0,0
    local label=frame.compact
    if frame.pin then
        local project=Route.projector(model:K2_GetActorLocation(),model.ModelScale,camera:K2_GetComponentLocation(),
            camera:K2_GetComponentRotation(),camera.FOVAngle,w,h)
        local prevX,prevY
        for i,pt in ipairs(frame.points) do
            local x,y=project(i==1 and player or pt)
            if x and prevX then line(prevX,prevY,x,y,w,h,true) end
            prevX,prevY=x,y
        end
        if frame.partial and prevX and prevX>6 and prevX<w-6 and prevY>30 and prevY<h-30 then
            rect(prevX,prevY,8,8,45,ink,2)
            rect(prevX,prevY,5,5,45,cyan,3)
        end
        local x,y,angle=Route.miniPin(w,h,project(frame.pin))
        if angle then
            for _,turn in ipairs({-39,39}) do
                local a=math.rad(angle+turn)
                local cx,cy=x-5*math.cos(a),y-5*math.sin(a)
                rect(cx,cy,16,7,angle+turn,ink,4)
                rect(cx,cy,13,3.6,angle+turn,gold,5)
            end
        elseif x then
            rect(x,y,15,15,45,ink,3)
            rect(x,y,12,12,45,gold,4)
            rect(x,y,7,7,45,ink,5)
            rect(x,y,3,3,45,white,6)
        end
        label=Route.miniLabel(frame.shortName,player,frame.pin,math.floor((w-55)/14))
    end
    if label then
        local width=w-38
        rect(2+width/2,h-12,width,23,0,ink,6)
        rect(3,h-12,2,23,0,frame.pin and gold or cyan,7)
        text(label,9,h-22,11,frame.pin and gold or white)
    end
    if frame.hintLine then
        local width=w-38
        rect(2+width/2,h-35,width,22,0,ink,6)
        rect(3,h-35,2,22,0,cyan,7)
        local small=utf8.len(frame.hintLine)>14 and 9 or 10
        text(Route.short(frame.hintLine,math.floor((width-30)/small)),9,h-45,small,cyan)
        text("F8",width-17,h-45,10,white)
    end
    hide(images,used)
    hide(labels,printed)
    return frame.status
end

function View.draw(model,camera,frame)
    local widget=model.FullScreenOverlayWidget
    if not valid(widget) or not valid(widget.Overlay) then View.clear(); return "unsupported" end
    local w,h=model.FullMapSize.X,model.FullMapSize.Y
    if w<300 or h<200 then View.clear(); return "unsupported" end
    setup(widget.Overlay,w,h)
    used,printed=0,0
    local status=frame.status
    local label=frame.label
    local info=frame.info
    local panel={w=math.min(766,w*.41),h=148,y=math.floor(h*.114)}
    local max=math.floor((panel.w-46)/27)
    local tip=frame.tip
    if frame.hintLine then
        local lines={}
        for i=1,utf8.len(tip),max do
            local start=utf8.offset(tip,i)
            local nextPos=utf8.offset(tip,i+max) or (#tip+1)
            lines[#lines+1]=tip:sub(start,nextPos-1)
        end
        panel.h=panel.h+math.max(0,#lines-1)*34
        tip=table.concat(lines,"\n")
    else
        tip=Route.short(tip,max)
    end
    panel.x=math.floor(w*.947-panel.w)
    if frame.pin and valid(camera) and camera.ProjectionType==0 and camera.FOVAngle>0 and camera.FOVAngle<179 then
        local project=Route.projector(model:K2_GetActorLocation(),model.ModelScale,camera:K2_GetComponentLocation(),
            camera:K2_GetComponentRotation(),camera.FOVAngle,w,h)
        local prevX,prevY
        local points={}
        for _,pt in ipairs(frame.points) do
            local x,y=project(pt)
            points[#points+1]={x=x,y=y}
            if prevX and x then line(prevX,prevY,x,y,w,h) end
            prevX,prevY=x,y
        end
        if frame.partial and prevX and prevX>0 and prevY>0 and prevX<w and prevY<h then
            rect(prevX,prevY,14,14,45,ink,2)
            rect(prevX,prevY,9,9,45,cyan,3)
        end
        local x,y=project(frame.pin)
        if x and x>=24 and x<=w-24 and y>=h*.076 and y<=h*.924 then
            if x>=panel.x-32 and y<panel.y+panel.h+32 then panel.y=math.floor(h*.884-panel.h) end
            rect(x,y,36,36,45,ink,3)
            rect(x,y,30,30,45,gold,4)
            rect(x,y,19,19,45,ink,5)
            rect(x,y,9,9,45,white,6)
            local width=Route.labelWidth(label)
            local left,top=Route.labelPosition(x,y,width,w,h,points,panel)
            if left then
                rect(left+width/2,top+28,width,56,0,ink,6)
                rect(left+3,top+28,5,56,0,gold,7)
                text(label,left+16,top+6,23,gold)
            end
        elseif x then
            local ax,ay,angle=Route.edge(x,y,w,h)
            if ax then
                if ax>=panel.x-48 and ay<panel.y+panel.h+48 then panel.y=math.floor(h*.884-panel.h) end
                for _,turn in ipairs({-42,42}) do
                    local a=math.rad(angle+turn)
                    local cx,cy=ax-14*math.cos(a),ay-14*math.sin(a)
                    rect(cx,cy,39,16,angle+turn,ink,5)
                    rect(cx,cy,32,9,angle+turn,gold,6)
                end
            end
            info="沿金色箭头方向找，或缩小地图"
        else
            info="目标在视野外，缩小或重置地图"
        end
    elseif frame.pin then status="layout" end
    local left,top,width=panel.x,panel.y,panel.w
    rect(left+width/2,top+panel.h/2,width,panel.h,0,ink,5)
    rect(left+3,top+panel.h/2,6,panel.h,0,cyan,6)
    text(Route.short(frame.title,max-5),left+22,top+8,24,white)
    text(Route.short(info,max),left+22,top+55,19,cyan)
    text(tip,left+22,top+98,18,white)
    hide(images,used)
    hide(labels,printed)
    return status
end
return View
