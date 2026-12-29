local Route=require("RsgRoute")
local View={}
local canvas,images,labels
local used,printed,screenW,screenH
local questCanvas,questSlot,qImages,qLabels,qUsed,qPrinted,qHeight
local PANEL_W=372
local ink={R=0.008,G=0.014,B=0.026,A=0.93}
local panelBg={R=0.014,G=0.022,B=0.036,A=0.88}
local headerBg={R=0.035,G=0.056,B=0.092,A=0.95}
local activeBg={R=0.032,G=0.125,B=0.168,A=0.84}
local stepBg={R=0.045,G=0.105,B=0.145,A=0.72}
local warnBg={R=0.22,G=0.048,B=0.024,A=0.92}
local border={R=0.26,G=0.36,B=0.46,A=0.45}
local cyan={R=0.14,G=0.92,B=1.0,A=1.0}
local gold={R=1.0,G=0.72,B=0.16,A=1.0}
local amber={R=1.0,G=0.58,B=0.24,A=1.0}
local green={R=0.34,G=0.92,B=0.54,A=1.0}
local white={R=0.97,G=0.97,B=0.95,A=1.0}
local muted={R=0.68,G=0.74,B=0.80,A=1.0}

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

local function clearQuest()
    if valid(questCanvas) then questCanvas:RemoveFromParent() end
    questCanvas,questSlot,qImages,qLabels,qHeight=nil,nil,nil,nil,nil
end

function View.clear()
    if valid(canvas) then canvas:RemoveFromParent() end
    canvas,images,labels=nil,nil,nil
    clearQuest()
end

local function pruneTag(container,tag)
    if not valid(container) then return end
    for i=container:GetChildrenCount()-1,0,-1 do
        local v=container:GetChildAt(i)
        if valid(v) and v:IsA("/Script/UMG.CanvasPanel") and v.ToolTipText and v.ToolTipText:ToString()==tag then
            v:RemoveFromParent()
        end
    end
end

local function setup(overlay,w,h,padding)
    if valid(canvas) and valid(canvas:GetParent()) and canvas:GetParent():GetFullName()==overlay:GetFullName() and screenW==w and screenH==h then return end
    if valid(canvas) then canvas:RemoveFromParent() end
    canvas,images,labels=nil,nil,nil
    pruneTag(overlay,"RSGMapLink")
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

local function drawRect(parent,pool,idx,x,y,w,h,angle,c,z)
    local e=pool[idx]
    if not e then
        local image=create("Image",parent)
        e={v=image,slot=place(parent,image,x-w/2,y-h/2,w,h,z)}
        pool[idx]=e
    end
    if e.hide then e.v:SetVisibility(3); e.hide=false end
    if e.c~=c then e.v:SetColorAndOpacity(c); e.c=c end
    if e.z~=z then e.slot:SetZOrder(z); e.z=z end
    if e.angle~=angle then e.v:SetRenderTransformAngle(angle); e.angle=angle end
    if e.w~=w or e.h~=h then e.slot:SetSize({X=w,Y=h}); e.w,e.h=w,h end
    local px,py=x-w/2,y-h/2
    if e.x~=px or e.y~=py then
        e.x,e.y=px,py
        e.slot:SetPosition({X=px,Y=py})
    end
end

local function drawText(parent,pool,idx,s,x,y,size,color,z)
    local e=pool[idx]
    if not e then
        local label=create("TextBlock",parent)
        local slot=place(parent,label,x,y,1,1,z or 8)
        slot:SetAutoSize(true)
        label:SetShadowOffset({X=1,Y=1})
        label:SetShadowColorAndOpacity(ink)
        e={v=label,slot=slot,z=z or 8}
        pool[idx]=e
    end
    if e.hide then e.v:SetVisibility(3); e.hide=false end
    if z and e.z~=z then e.slot:SetZOrder(z); e.z=z end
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

local function rect(x,y,w,h,angle,c,z)
    used=used+1
    drawRect(canvas,images,used,x,y,w,h,angle,c,z)
end

local function text(s,x,y,size,color,z)
    printed=printed+1
    drawText(canvas,labels,printed,s,x,y,size,color,z)
end

local function qBox(x,y,w,h,c,z)
    qUsed=qUsed+1
    drawRect(questCanvas,qImages,qUsed,x+w/2,y+h/2,w,h,0,c,z)
end

local function qText(s,x,y,size,color,z)
    qPrinted=qPrinted+1
    drawText(questCanvas,qLabels,qPrinted,s,x,y,size,color,z or 8)
end

local function hide(pool,from)
    if not pool then return end
    for i=from+1,#pool do
        local e=pool[i]
        if not e.hide then e.v:SetVisibility(1); e.hide=true end
    end
end

local function line(x,y,b,c,w,h,mini)
    local inset,top,bottom=mini and 4 or 0,mini and 24 or 0,mini and 14 or 0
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

local function arrow(x,y,angle,color,mini)
    local arm=mini and 5 or 14
    for _,turn in ipairs({-40,40}) do
        local a=math.rad(angle+turn)
        local cx,cy=x-arm*math.cos(a),y-arm*math.sin(a)
        rect(cx,cy,mini and 16 or 39,mini and 7 or 16,angle+turn,ink,5)
        rect(cx,cy,mini and 13 or 32,mini and 3.6 or 9,angle+turn,color,6)
    end
end

local function ladder(x,y,via,mini)
    local size=mini and 17 or 34
    local up=via.exit.Z>via.entry.Z
    rect(x,y,size,size,0,ink,5)
    arrow(x,y+(up and -1 or 1)*size*.27,up and -90 or 90,cyan,mini)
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

-- Locate the full-screen HUD CanvasPanel enclosing the minimap holder so the MMO
-- quest tracker renders right below the top-right minimap without 260x260 clipping.
local function findHudCanvas(widget)
    local cur=widget
    for _=1,6 do
        if not valid(cur) or not cur.GetParent then break end
        local ok,p=pcall(cur.GetParent,cur)
        if not ok or not valid(p) then break end
        if p:IsA("/Script/UMG.CanvasPanel") then return p,cur end
        cur=p
    end
    local ok,huds=pcall(FindAllOf,"Widget_HUD_C")
    if ok and huds then
        for _,h in ipairs(huds) do
            if valid(h) and h:IsVisible() and valid(h.WidgetTree) and valid(h.WidgetTree.RootWidget) then
                local root=h.WidgetTree.RootWidget
                if root:IsA("/Script/UMG.CanvasPanel") then return root,nil end
            end
        end
    end
end

local function computeQuestAnchor(widget,anchorChild,mapW,mapH)
    local rightX,topY=-24,mapH+34
    if valid(anchorChild) and valid(anchorChild.Slot) and anchorChild.Slot:IsA("/Script/UMG.CanvasPanelSlot") then
        pcall(function()
            local s=anchorChild.Slot
            local a=s:GetAnchors()
            local pos=s:GetPosition()
            local align=s:GetAlignment()
            local sz=s:GetSize()
            if a and a.Maximum and a.Maximum.X>=0.9 and a.Minimum and a.Minimum.Y<=0.1 then
                local mh=mapH
                if anchorChild~=widget and anchorChild.GetDesiredSize then
                    local des=anchorChild:GetDesiredSize()
                    if des and des.Y>mh and des.Y<460 then mh=des.Y end
                end
                local boxW=math.max(mapW,sz and sz.X or 0)
                local boxH=math.max(mh,sz and sz.Y or 0)
                local rx=(pos and pos.X or -24)+(1-(align and align.X or 1))*boxW
                local ty=(pos and pos.Y or 24)+(1-(align and align.Y or 0))*boxH+10
                rightX=math.min(-8,math.max(-140,rx))
                topY=math.max(mapH+20,math.min(540,ty))
            end
        end)
    end
    return rightX,topY
end

local function setupQuest(widget,fallbackOverlay,mapW,mapH)
    local hudCanvas,anchorChild=findHudCanvas(widget)
    local target=hudCanvas or fallbackOverlay
    if valid(questCanvas) and valid(questCanvas:GetParent()) and
        questCanvas:GetParent():GetFullName()==target:GetFullName() then
        return hudCanvas~=nil
    end
    clearQuest()
    pruneTag(target,"RSGQuestTracker")
    questCanvas=create("CanvasPanel",target)
    questCanvas:SetToolTipText(FText("RSGQuestTracker"))
    pcall(function() questCanvas:SetClipping(0) end)
    if hudCanvas then
        local rightX,topY=computeQuestAnchor(widget,anchorChild,mapW,mapH)
        questSlot=hudCanvas:AddChildToCanvas(questCanvas)
        pcall(function() questSlot:SetAnchors({Minimum={X=1,Y=0},Maximum={X=1,Y=0}}) end)
        pcall(function() questSlot:SetAlignment({X=1,Y=0}) end)
        questSlot:SetPosition({X=rightX,Y=topY})
        questSlot:SetSize({X=PANEL_W,Y=120})
        questSlot:SetZOrder(180)
    else
        questSlot=fallbackOverlay:AddChildToOverlay(questCanvas)
        questSlot:SetHorizontalAlignment(0)
        questSlot:SetVerticalAlignment(0)
        questSlot:SetPadding({Left=0,Top=mapH+8,Right=0,Bottom=0})
    end
    qImages,qLabels,qHeight={},{},120
    return hudCanvas~=nil
end

function View.reset(model)
    View.clear()
    local widget=hud()
    if widget then
        local overlay=widget.ExplorableMinimapOverview:GetParent()
        pruneTag(overlay,"RSGMapLink")
        pruneTag(overlay,"RSGQuestTracker")
        local hc=findHudCanvas(widget)
        if hc then pruneTag(hc,"RSGQuestTracker") end
    end
    if valid(model) and valid(model.FullScreenOverlayWidget) then
        pruneTag(model.FullScreenOverlayWidget.Overlay,"RSGMapLink")
    end
end

-- Render a clean MMO-style quest tracker panel directly below the top-right minimap.
-- Every line is CJK-wrapped to PANEL_W with zero truncation and dynamic height.
local function renderQuestPanel(frame)
    qUsed,qPrinted=0,0
    -- Reserve index 1..5 for outer panel background + subtle 1px border (filled once height is known).
    local bgIdx=1
    qUsed=5
    local padX=12
    local y=0

    -- 1. Header bar
    local titleStr="【任务】"..(frame.questTitle or frame.targetTitle or "").." · "..(frame.mode or "")
    local titleLines=Route.wrap(titleStr,28)
    if #titleLines==0 then titleLines={"【任务】追踪中"} end
    local headH=math.max(30,8+#titleLines*19+6)
    qBox(1,1,PANEL_W-2,headH,headerBg,1)
    qBox(1,1,3,headH,gold,2)
    for i,ln in ipairs(titleLines) do
        qText(ln,padX,6+(i-1)*19,12,gold,8)
    end
    local toggleHint=frame.compactMode and "[F7展开]" or "[F7收起]"
    qText(toggleHint,PANEL_W-64,8,9,muted,8)
    y=headH+2

    -- 2. Missable / mutually-exclusive warning strip (always shown even in compact mode)
    if frame.warns and #frame.warns>0 then
        local warnStart=y
        local wy=y+5
        for _,wtext in ipairs(frame.warns) do
            for _,ln in ipairs(Route.wrap("⚠ "..wtext,38)) do
                qText(ln,padX,wy,10,amber,8)
                wy=wy+17
            end
        end
        local wh=wy-warnStart+4
        qBox(1,warnStart,PANEL_W-2,wh,warnBg,1)
        qBox(1,warnStart,3,wh,amber,2)
        y=warnStart+wh+2
    end

    -- 3. Current Action section (live dynamic MMO verb + distance / door / teleport)
    local actStart=y
    local ay=y+6
    local headline=frame.actionHeadline or frame.info or ""
    for _,ln in ipairs(Route.wrap("▶ "..headline,36)) do
        qText(ln,padX,ay,11,cyan,8)
        ay=ay+19
    end
    if not frame.compactMode then
        if frame.actionDetail and frame.actionDetail~="" then
            ay=ay+2
            for _,ln in ipairs(Route.wrap(frame.actionDetail,40)) do
                qText(ln,padX+6,ay,10,white,8)
                ay=ay+17
            end
        end
        if frame.entranceTip and frame.entranceTip~="" then
            ay=ay+2
            for _,ln in ipairs(Route.wrap("入口提示："..frame.entranceTip,40)) do
                qText(ln,padX+6,ay,10,gold,8)
                ay=ay+17
            end
        end
    end
    local actH=ay-actStart+5
    qBox(1,actStart,PANEL_W-2,actH,activeBg,1)
    qBox(1,actStart,3,actH,cyan,2)
    y=actStart+actH+2

    -- Compact combat mode stops here: sleek 2-3 line bar right below minimap.
    if not frame.compactMode then
        local MAX_H=620

        -- 4. Full Quest Chain Checklist (for prerequisite quests)
        if frame.stages and #frame.stages>0 and y<MAX_H-60 then
            qBox(padX,y+1,PANEL_W-padX*2,1,border,2)
            y=y+6
            local activeNum=1
            for i,st in ipairs(frame.stages) do
                if st.state=="active" then activeNum=i; break end
            end
            qText("任务进度 ("..(frame.guestIndex or activeNum).."/"..(frame.guestCount or #frame.stages)..")",padX,y,10,gold,8)
            y=y+18
            for _,st in ipairs(frame.stages) do
                if y>MAX_H-40 then break end
                local icon=st.state=="done" and "✔ " or st.state=="active" and "▶ " or "○ "
                local color=st.state=="done" and green or st.state=="active" and cyan or muted
                local suffix=(st.place and st.place~="" and st.state~="done") and (" ["..st.place.."]") or ""
                local lines=Route.wrap(icon..st.num..". "..st.title..suffix,40)
                local rowStart=y
                for _,ln in ipairs(lines) do
                    qText(ln,padX+4,y,10,color,8)
                    y=y+17
                end
                if st.state=="active" then
                    qBox(4,rowStart-1,PANEL_W-8,y-rowStart+2,stepBg,1)
                    qBox(4,rowStart-1,2,y-rowStart+2,cyan,2)
                end
                y=y+2
            end
        end

        -- 5. Step-by-Step Guide (all steps wrapped cleanly, F8 advances highlight cursor)
        local steps=frame.steps
        if steps and #steps>0 and (frame.showSteps or not frame.stages or #frame.stages==0) and y<MAX_H-50 then
            qBox(padX,y+1,PANEL_W-padX*2,1,border,2)
            y=y+6
            local cur=frame.stepIndex or 1
            if cur>#steps then cur=1 end
            local stepHead="步骤指引 ("..cur.."/"..#steps..")"..(#steps>1 and "  [F8下一步]" or "")
            qText(stepHead,padX,y,10,gold,8)
            y=y+18
            -- Decide whether we can show full instructions for every step or condense non-active ones.
            local totalLines=0
            for _,st in ipairs(steps) do totalLines=totalLines+#Route.wrap(st.text,39) end
            local fullAll=(y+totalLines*17+#steps*4)<=MAX_H
            for i,st in ipairs(steps) do
                if y>MAX_H-24 then break end
                local isActive=(i==cur)
                local isDone=(i<cur)
                local icon=isActive and "▶ " or isDone and "✔ " or "○ "
                local color=isActive and white or isDone and green or muted
                local body=(fullAll or isActive) and st.text or st.short
                local lines=Route.wrap(icon..i..". "..body,39)
                local rowStart=y
                for _,ln in ipairs(lines) do
                    qText(ln,padX+4,y,10,color,8)
                    y=y+17
                end
                if isActive then
                    qBox(4,rowStart-1,PANEL_W-8,y-rowStart+2,stepBg,1)
                    qBox(4,rowStart-1,2,y-rowStart+2,gold,2)
                end
                y=y+3
            end
        end
    end

    local totalH=y+6
    -- Outer dark panel background + crisp 1px border
    drawRect(questCanvas,qImages,bgIdx,PANEL_W/2,totalH/2,PANEL_W,totalH,0,panelBg,0)
    drawRect(questCanvas,qImages,bgIdx+1,PANEL_W/2,0.5,PANEL_W,1,0,border,2)
    drawRect(questCanvas,qImages,bgIdx+2,PANEL_W/2,totalH-0.5,PANEL_W,1,0,border,2)
    drawRect(questCanvas,qImages,bgIdx+3,0.5,totalH/2,1,totalH,0,border,2)
    drawRect(questCanvas,qImages,bgIdx+4,PANEL_W-0.5,totalH/2,1,totalH,0,border,2)
    if questSlot and qHeight~=totalH then
        pcall(function() questSlot:SetSize({X=PANEL_W,Y=totalH}) end)
        qHeight=totalH
    end
    hide(qImages,qUsed)
    hide(qLabels,qPrinted)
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
    -- Keep the minimap itself clean: draw ONLY route line, target pin/arrow, and ladder marker.
    if frame.pin then
        local project=Route.projector(model:K2_GetActorLocation(),model.ModelScale,camera:K2_GetComponentLocation(),
            camera:K2_GetComponentRotation(),camera.FOVAngle,w,h)
        local prevX,prevY
        for _,pt in ipairs(frame.points) do
            local x,y=project(pt)
            if x and prevX then line(prevX,prevY,x,y,w,h,true) end
            prevX,prevY=x,y
        end
        local function pin(p)
            local x,y,bx,by=project(p)
            return Route.miniPin(w,h,x,y,bx,by,false)
        end
        local x,y,angle=pin(frame.pin)
        if angle then
            if not frame.via then arrow(x,y,angle,gold,true) end
        elseif x then
            rect(x,y,15,15,45,ink,3)
            rect(x,y,12,12,45,gold,4)
            rect(x,y,7,7,45,ink,5)
            rect(x,y,3,3,45,white,6)
        end
        if frame.via then
            local v=frame.via
            local lx,ly,turn=pin(v.entry)
            if turn then arrow(lx,ly,turn,cyan,true)
            elseif lx then ladder(lx,ly,v,true) end
        end
    end
    hide(images,used)
    hide(labels,printed)

    -- Render the full MMO Quest Tracker panel right below the top-right minimap.
    setupQuest(widget,parent,size.X,size.Y)
    renderQuestPanel(frame)
    return frame.status
end

function View.draw(model,camera,frame)
    clearQuest()
    local widget=model.FullScreenOverlayWidget
    if not valid(widget) or not valid(widget.Overlay) then View.clear(); return "unsupported" end
    local w,h=model.FullMapSize.X,model.FullMapSize.Y
    if w<300 or h<200 then View.clear(); return "unsupported" end
    setup(widget.Overlay,w,h)
    used,printed=0,0
    local status=frame.status
    local label=frame.label

    -- Pre-compute wrapped MMO panel sections on the fullscreen map so nothing is ever cut off.
    local panelW=math.min(760,math.floor(w*0.38))
    local maxU=math.max(24,math.floor((panelW-48)/13.5))
    local headLines=Route.wrap("【任务】"..(frame.questTitle or frame.targetTitle or "").." · "..(frame.mode or ""),math.max(20,maxU-4))
    local warnLines={}
    for _,wt in ipairs(frame.warns or {}) do
        for _,ln in ipairs(Route.wrap("⚠ "..wt,maxU)) do warnLines[#warnLines+1]=ln end
    end
    local actLines=Route.wrap("▶ "..(frame.actionHeadline or frame.info or ""),maxU)
    local detailLines={}
    if frame.actionDetail and frame.actionDetail~="" then
        for _,ln in ipairs(Route.wrap(frame.actionDetail,maxU+2)) do detailLines[#detailLines+1]=ln end
    end
    if frame.entranceTip and frame.entranceTip~="" then
        for _,ln in ipairs(Route.wrap("入口提示："..frame.entranceTip,maxU+2)) do detailLines[#detailLines+1]=ln end
    end
    local stageRows={}
    for _,st in ipairs(frame.stages or {}) do
        local icon=st.state=="done" and "✔ " or st.state=="active" and "▶ " or "○ "
        local suf=(st.place and st.place~="" and st.state~="done") and (" ["..st.place.."]") or ""
        local col=st.state=="done" and green or st.state=="active" and cyan or muted
        for _,ln in ipairs(Route.wrap(icon..st.num..". "..st.title..suf,maxU+2)) do
            stageRows[#stageRows+1]={text=ln,color=col}
        end
    end
    local stepRows={}
    local steps=frame.steps or {}
    local curStep=frame.stepIndex or 1
    if curStep>#steps then curStep=1 end
    for i,st in ipairs(steps) do
        local icon=i==curStep and "▶ " or i<curStep and "✔ " or "○ "
        local col=i==curStep and white or i<curStep and green or muted
        for _,ln in ipairs(Route.wrap(icon..i..". "..st.text,maxU+2)) do
            stepRows[#stepRows+1]={text=ln,color=col}
        end
    end

    local estH=24+#headLines*34
        +(#warnLines>0 and (#warnLines*28+14) or 0)
        +#actLines*30+14
        +(#detailLines>0 and (#detailLines*27+8) or 0)
        +(#stageRows>0 and (32+#stageRows*27+10) or 0)
        +(#stepRows>0 and (32+#stepRows*27+10) or 0)
        +14
    local panel={w=panelW,h=math.min(math.floor(h*0.78),estH),y=math.floor(h*0.11)}
    panel.x=math.floor(w*0.955-panel.w)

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
        local lx,ly
        if frame.via then lx,ly=project(frame.via.entry) end
        local x,y=project(frame.pin)
        if x and x>=24 and x<=w-24 and y>=h*.076 and y<=h*.924 then
            if x>=panel.x-32 and y<panel.y+panel.h+32 and panel.h<h*0.42 then panel.y=math.floor(h*.884-panel.h) end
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
        elseif x and not frame.via then
            local ax,ay,angle=Route.edge(x,y,w,h)
            if ax then
                if ax>=panel.x-48 and ay<panel.y+panel.h+48 and panel.h<h*0.42 then panel.y=math.floor(h*.884-panel.h) end
                arrow(ax,ay,angle,gold)
            end
        end
        if lx then
            if lx>=24 and lx<=w-24 and ly>=h*.076 and ly<=h*.924 then
                ladder(lx,ly,frame.via,false)
            else
                local ax,ay,angle=Route.edge(lx,ly,w,h)
                if ax then arrow(ax,ay,angle,cyan) end
            end
        end
    elseif frame.pin then status="layout" end

    -- Draw the fullscreen MMO Quest Panel
    local left,top,pw=panel.x,panel.y,panel.w
    local cy=top+12
    local limitY=top+panel.h-14
    rect(left+pw/2,top+panel.h/2,pw,panel.h,0,panelBg,5)
    rect(left+3,top+panel.h/2,6,panel.h,0,gold,6)
    for _,ln in ipairs(headLines) do
        if cy>limitY then break end
        text(ln,left+22,cy,22,gold,8)
        cy=cy+34
    end
    if #warnLines>0 and cy<limitY then
        local ws=cy
        for _,ln in ipairs(warnLines) do
            if cy>limitY then break end
            text(ln,left+22,cy+4,17,amber,8)
            cy=cy+28
        end
        rect(left+pw/2,(ws+cy+6)/2,pw-12,cy-ws+8,0,warnBg,6)
        cy=cy+10
    end
    local as=cy
    for _,ln in ipairs(actLines) do
        if cy>limitY then break end
        text(ln,left+22,cy+4,19,cyan,8)
        cy=cy+30
    end
    rect(left+pw/2,(as+cy+6)/2,pw-12,cy-as+8,0,activeBg,6)
    cy=cy+10
    for _,ln in ipairs(detailLines) do
        if cy>limitY then break end
        text(ln,left+26,cy,17,white,8)
        cy=cy+27
    end
    if #stageRows>0 and cy<limitY-36 then
        cy=cy+6
        rect(left+pw/2,cy,pw-36,2,0,border,6)
        cy=cy+8
        text("任务进度",left+22,cy,17,gold,8)
        cy=cy+28
        for _,r in ipairs(stageRows) do
            if cy>limitY then break end
            text(r.text,left+26,cy,17,r.color,8)
            cy=cy+27
        end
    end
    if #stepRows>0 and cy<limitY-36 then
        cy=cy+6
        rect(left+pw/2,cy,pw-36,2,0,border,6)
        cy=cy+8
        text("步骤指引 ("..curStep.."/"..#steps..")  [F8 下一步]",left+22,cy,17,gold,8)
        cy=cy+28
        for _,r in ipairs(stepRows) do
            if cy>limitY then break end
            text(r.text,left+26,cy,17,r.color,8)
            cy=cy+27
        end
    end
    hide(images,used)
    hide(labels,printed)
    return status
end
return View
