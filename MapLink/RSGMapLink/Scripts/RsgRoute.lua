-- This protocol contains text and identifiers only. Never evaluate data from the desktop app.
local Route = {}
local function fields(row)
    local out = {}
    for field in (row .. "\t"):gmatch("([^\t]*)\t") do out[#out+1] = field end
    return out
end

local validStages = { done = true, active = true, todo = true, skip = true }

function Route.parse(data, now)
    if not data or #data > 131072 or data:sub(-5) ~= "\nend\n" then return end
    local result = { zones = {}, hints = {}, warns = {}, stages = {} }
    local count = 0
    for row in data:gmatch("[^\n]+") do
        count = count + 1
        local f = fields(row)
        if count == 1 then
            local stamp = tonumber(f[2])
            if f[1] ~= "RSG1" or not stamp or stamp < now - 15 or stamp > now + 5 or
                #f ~= 3 or #f[3] ~= 32 or not f[3]:match("^%x+$") then return end
            result.session = f[3]
        elseif count == 2 then
            if f[1] ~= "target" or #f ~= 8 or not f[2]:match("^%d+$") or
                not f[3]:match("^[%w_]*$") or #f[3] > 128 then return end
            result.id, result.item, result.title, result.goal, result.mode, result.start, result.hint =
                tonumber(f[2]), f[3], f[4], f[5], f[6], f[7], f[8]
        elseif f[1] == "hint" and #f == 3 and #result.hints < 12 then
            if #f[2] > 120 or #f[3] > 500 or not utf8.len(f[2]) or not utf8.len(f[3]) then return end
            result.hints[#result.hints+1] = { short = f[2], text = f[3] }
        elseif f[1] == "quest" and #f == 4 then
            if #f[2] > 180 or #f[3] > 48 or #f[4] > 480 or
                not utf8.len(f[2]) or not utf8.len(f[3]) or not utf8.len(f[4]) then return end
            result.quest = { title = f[2], verb = f[3], summary = f[4] }
        elseif f[1] == "warn" and #f == 2 and #result.warns < 3 then
            if #f[2] > 360 or not utf8.len(f[2]) then return end
            result.warns[#result.warns+1] = f[2]
        elseif f[1] == "stage" and #f == 5 and #result.stages < 12 then
            if not validStages[f[2]] or #f[3] > 24 or #f[4] > 200 or #f[5] > 140 or
                not utf8.len(f[3]) or not utf8.len(f[4]) or not utf8.len(f[5]) then return end
            result.stages[#result.stages+1] = { state = f[2], num = f[3], title = f[4], place = f[5] }
        elseif f[1] == "entrance" and #f == 2 then
            if #f[2] > 420 or not utf8.len(f[2]) then return end
            result.entrance = f[2]
        elseif f[1] == "zone" and #f == 11 and count < 512 then
            local id = tonumber(f[2])
            if not id or not tonumber(f[4]) or result.zones[id] then return end
            result.zones[id] = { key=f[3], seed=tonumber(f[4]), name=f[5], door=f[6],
                nextId=tonumber(f[7]), nextKey=f[8], nextName=f[9], kind=f[10], path=f[11] }
        elseif row ~= "end" then return end
    end
    if result.id==0 and result.item=="" and #result.hints>0 and next(result.zones)==nil then
        result.hintsOnly=true
        return result
    end
    if result.zones[result.id] then return result end
end

function Route.step(request, id, key, seed)
    if request.hintsOnly then return "puzzle" end
    local z = request.zones[id]
    if not z then return "travel" end
    if z.key ~= key or z.seed ~= seed then return "world" end
    if request.id == id then return request.item ~= "" and "item" or "area", z end
    local dest = request.zones[z.nextId]
    if not dest or dest.key ~= z.nextKey or z.door == "" then return "travel", z end
    return "door", z
end

function Route.dist(a,b)
    local x,y,z = a.X-b.X, a.Y-b.Y, a.Z-b.Z
    return math.sqrt(x*x + y*y + z*z)
end

local function horizontal(a,b)
    local dx,dy=a.X-b.X,a.Y-b.Y
    return math.sqrt(dx*dx+dy*dy)
end

-- The navigation system can project a target onto a different floor, even for
-- a "complete" path. Allow for the pawn capsule and the pickup's height above ground.
function Route.walkable(points,start,goal)
    if #points<2 then return false end
    local a,b=points[1],points[#points]
    if horizontal(a,start)>125 or math.abs(a.Z-start.Z)>155 or
       horizontal(b,goal)>115 or math.abs(b.Z-goal.Z)>130 then return false end
    for i,pt in ipairs(points) do
        if not (math.abs(pt.X)<1e9 and math.abs(pt.Y)<1e9 and math.abs(pt.Z)<1e9) then return false end
        local prev=points[i-1]
        if prev then
            local dz=math.abs(pt.Z-prev.Z)
            if dz>180 and dz>1.25*horizontal(pt,prev) then return false end
        end
    end
    return true
end

function Route.atLink(a,b)
    return horizontal(a,b)<=35 and math.abs(a.Z-b.Z)<=110
end

function Route.inPickupRange(player,pin)
    return math.abs(player.Z-pin.Z)<=175 and Route.dist(player,pin)<750
end

local function distanceAlong(points)
    local total=0
    for i=2,#points do total=total+Route.dist(points[i-1],points[i]) end
    return total
end

-- ENavLinkDirection: both, start->end, end->start. Only the approach to the
-- chosen ladder is drawn. The exit leg is a reachability check, never a line
-- through the ceiling. Cap synchronous path queries on the game thread.
function Route.ladderPlan(player,goal,links,walk)
    local candidates={}
    local function consider(entry,exit)
        local climb=Route.dist(entry,exit)
        local estimate=Route.dist(player,entry)+climb+Route.dist(exit,goal)
        local mismatch=math.abs(player.Z-entry.Z)+math.abs(goal.Z-exit.Z)
        candidates[#candidates+1]={entry=entry,exit=exit,climb=climb,order=estimate+mismatch,
            action=exit.Z>entry.Z and "先上梯" or "先下梯"}
    end
    for _,link in ipairs(links) do
        if math.abs(link.a.Z-link.b.Z)>150 then
            if link.direction==0 or link.direction==1 then consider(link.a,link.b) end
            if link.direction==0 or link.direction==2 then consider(link.b,link.a) end
        end
    end
    table.sort(candidates,function(a,b) return a.order<b.order end)
    local budget,best=8
    local function leg(a,b)
        if Route.atLink(a,b) then return {} end
        if budget<=0 then return end
        budget=budget-1
        local points=walk(a,b)
        if points and #points>=2 then return points end
    end
    for _,v in ipairs(candidates) do
        if budget<=0 then break end
        local first=leg(player,v.entry)
        local last=first and leg(v.exit,goal)
        if last then
            v.cost=distanceAlong(first)+v.climb+distanceAlong(last)
            if not best or v.cost<best.cost then
                v.points=first
                best=v
            end
        end
    end
    return best
end

function Route.betterDoor(player,best,candidate)
    local gap=Route.dist(player,candidate.pin)
    local points=candidate.points
    local near=gap<=115 and math.abs(player.Z-candidate.pin.Z)<=100
    candidate.rank=near and 0 or #points<2 and 3 or candidate.partial and 2 or 1
    candidate.cost=#points>1 and distanceAlong(points)+Route.dist(points[#points],candidate.pin) or gap
    if not best or candidate.rank<best.rank or (candidate.rank==best.rank and
        (candidate.cost<best.cost-50 or (math.abs(candidate.cost-best.cost)<=50 and candidate.preferred))) then
        return candidate
    end
    return best
end

function Route.vec(v)
    return {X=v.X,Y=v.Y,Z=v.Z}
end

function Route.short(s, max)
    if not s or not utf8.len(s) then return "" end
    local p = utf8.offset(s, max + 1)
    return p and p <= #s and s:sub(1,p-1) .. "…" or s
end

-- Display-width unit: CJK/full-width characters = 2, ASCII/half-width = 1.
function Route.charWidth(cp)
    if cp >= 0x1100 then return 2 end
    return 1
end

local noLineStart = {
    [0x3002]=true, [0xFF0C]=true, [0x3001]=true, [0xFF1B]=true, [0xFF1A]=true,
    [0xFF01]=true, [0xFF1F]=true, [0xFF09]=true, [0x300B]=true, [0x3011]=true,
    [0x300D]=true, [0x300F]=true, [0x00B7]=true, [41]=true, [44]=true, [46]=true, [93]=true
}

-- CJK-aware multi-line wrapper: never drops characters, respects explicit newlines.
function Route.wrap(text, maxUnits)
    if not text or text == "" or not utf8.len(text) then return {} end
    maxUnits = math.max(6, maxUnits or 36)
    local lines = {}
    for para in (text .. "\n"):gmatch("([^\n]*)\n") do
        if para == "" then
            -- Skip blank trailing lines from the sentinel newline.
        else
            local buf, units = {}, 0
            for _, cp in utf8.codes(para) do
                local ch = utf8.char(cp)
                local w = Route.charWidth(cp)
                if units + w > maxUnits and #buf > 0 then
                    if noLineStart[cp] and units + w <= maxUnits + 2 then
                        buf[#buf+1] = ch
                        lines[#lines+1] = table.concat(buf)
                        buf, units = {}, 0
                    else
                        lines[#lines+1] = table.concat(buf)
                        buf, units = { ch }, w
                    end
                else
                    buf[#buf+1] = ch
                    units = units + w
                end
            end
            if #buf > 0 then lines[#lines+1] = table.concat(buf) end
        end
    end
    return lines
end

function Route.distanceText(player, pin)
    local meters = math.floor(Route.dist(player, pin) / 100 + 0.5)
    local dz = (pin.Z - player.Z) / 100
    if math.abs(dz) >= 1.8 then
        return meters .. "m · " .. (dz > 0 and "高" or "低") .. math.floor(math.abs(dz) + 0.5) .. "m"
    end
    return meters .. "m · 同层"
end

-- Both maps capture a scaled copy of the zone. Transform by the live capture,
-- not the player's camera. All drawing uses the same units as the native icon canvas.
function Route.projector(origin,scale,eye,rotation,fov,w,h)
    local p,y,r=math.rad(rotation.Pitch),math.rad(rotation.Yaw),math.rad(rotation.Roll)
    local cp,sp,cy,sy,cr,sr=math.cos(p),math.sin(p),math.cos(y),math.sin(y),math.cos(r),math.sin(r)
    local focal=w*0.5/math.tan(math.rad(fov)*0.5)
    return function(v)
        local dx=origin.X+scale.X*v.X-eye.X
        local dy=origin.Y+scale.Y*v.Y-eye.Y
        local dz=origin.Z+scale.Z*v.Z-eye.Z
        local ground=cy*dx+sy*dy
        local depth=cp*ground+sp*dz
        local right=-sy*dx+cy*dy
        local up=-sp*ground+cp*dz
        local u,v=cr*right-sr*up,-sr*right-cr*up
        if depth<=0.01 then return nil,nil,u,v end
        return w*0.5+focal*u/depth,h*0.5+focal*v/depth
    end
end

-- The overview has its own title and difficulty badge. Keep the path and target
-- inside its usable rectangle, even if the 3D point has crossed the camera plane.
function Route.miniPin(w,h,x,y,behindX,behindY,secondRow)
    local cx,cy=w/2,h/2
    local dx,dy=x and x-cx or behindX,y and y-cy or behindY
    if not dx or not dy or dx~=dx or dy~=dy then return end
    local limitX,limitY=cx-11,cy-(dy>0 and (secondRow and 56 or 36) or 35)
    if x and math.abs(dx)<=limitX and math.abs(dy)<=limitY then return x,y end
    local length=math.max(math.abs(dx),math.abs(dy))
    if length<.0001 or length==math.huge then return end
    local ratio=math.min(limitX/math.max(.000001,math.abs(dx)),limitY/math.max(.000001,math.abs(dy)))
    return cx+dx*ratio,cy+dy*ratio,math.deg(math.atan(dy,dx))
end

function Route.miniLabel(name,player,pin,chars)
    local meters=math.floor(Route.dist(player,pin)/100+.5)
    local dz=(pin.Z-player.Z)/100
    local delta=""
    if math.abs(dz)>=1.8 then delta=(dz>0 and "  高" or "  低")..math.floor(math.abs(dz)+.5).."m" end
    local distance="  "..meters.."m"
    local budget=math.max(2,chars-math.ceil((utf8.len(distance)+utf8.len(delta))*.62))
    return Route.short(name,budget)..distance..delta
end

-- Clip before passing lengths and angles to Slate, including when zoomed past an endpoint.
function Route.clip(x,y,b,c,w,h)
    local dx,dy=b-x,c-y
    local lo,hi=0,1
    local function bound(p,q)
        if p==0 then return q>=0 end
        if p<0 then lo=math.max(lo,q/p) else hi=math.min(hi,q/p) end
        return lo<=hi
    end
    if bound(-dx,x) and bound(dx,w-x) and bound(-dy,y) and bound(dy,h-y) then
        return x+dx*lo,y+dy*lo,x+dx*hi,y+dy*hi
    end
end
-- Prefer a label on the side away from the approach. Avoid the native legend and controls.
function Route.labelPosition(x,y,width,w,h,points,panel)
    local bottom=h*.915
    local top=h*.105
    local margin=w*.039
    local best,px,py=math.huge
    local function try(l,t,cost)
        if t<top or t+56>bottom or l<margin or l+width>w-margin then return end
        if l<w*.17 and (t<h*.47 or t>h*.70) then cost=cost+300 end
        if l+width>panel.x and t<panel.y+panel.h and t+56>panel.y then cost=cost+500 end
        for i,v in ipairs(points) do
            local prev=points[i-1]
            if prev and v.x and prev.x and Route.clip(prev.x-l+8,prev.y-t+8,v.x-l+8,v.y-t+8,width+16,72) then
                cost=cost+10
            end
        end
        if cost<best then best,px,py=cost,l,t end
    end
    try(x+36,y-28,0)
    try(x-width-36,y-28,0)
    try(x-width/2,y-96,1)
    try(x-width/2,y+40,1)
    try(x+26,y+26,2)
    try(x-width-26,y+26,2)
    try(x+26,y-82,2)
    try(x-width-26,y-82,2)
    if best<250 then return px,py end
end

function Route.labelWidth(value)
    local width=0
    for _,rune in utf8.codes(value) do
        width=width+(rune==32 and 8 or rune==109 and 28 or rune<128 and 19 or 31)
    end
    return width+38
end

-- Direction on the camera plane. The inset leaves room for the game's header and footer.
function Route.edge(x,y,w,h)
    local dx,dy=x-w/2,y-h/2
    local length=math.sqrt(dx*dx+dy*dy)
    if length<1 or length~=length or length==math.huge then return end
    local scale=math.min((w*.46)/math.max(.001,math.abs(dx)),(h*.385)/math.max(.001,math.abs(dy)))
    local px,py=w/2+dx*scale,h/2+dy*scale
    if px<w*.16 and (py<h*.48 or py>h*.70) then px=w*.16 end
    return px,py,math.deg(math.atan(dy,dx))
end
return Route
