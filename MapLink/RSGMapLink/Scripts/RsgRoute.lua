-- This protocol contains text and identifiers only. Never evaluate data from the desktop app.
local Route = {}
local function fields(row)
    local out = {}
    for field in (row .. "\t"):gmatch("([^\t]*)\t") do out[#out+1] = field end
    return out
end

function Route.parse(data, now)
    if not data or #data > 131072 or data:sub(-5) ~= "\nend\n" then return end
    local result = { zones = {} }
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
        elseif f[1] == "zone" and #f == 11 and count < 512 then
            local id = tonumber(f[2])
            if not id or not tonumber(f[4]) or result.zones[id] then return end
            result.zones[id] = { key=f[3], seed=tonumber(f[4]), name=f[5], door=f[6],
                nextId=tonumber(f[7]), nextKey=f[8], nextName=f[9], kind=f[10], path=f[11] }
        elseif row ~= "end" then return end
    end
    if result.zones[result.id] then return result end
end

function Route.step(request, id, key, seed)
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

function Route.vec(v)
    return {X=v.X,Y=v.Y,Z=v.Z}
end

function Route.short(s, max)
    if not s or not utf8.len(s) then return "" end
    local p = utf8.offset(s, max + 1)
    return p and p <= #s and s:sub(1,p-1) .. "…" or s
end

-- The fullscreen map captures a scaled copy of the zone. Transform by the live capture,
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
        if depth<=0.01 then return end
        local right=-sy*dx+cy*dy
        local up=-sp*ground+cp*dz
        return w*0.5+focal*(cr*right-sr*up)/depth, h*0.5-focal*(sr*right+cr*up)/depth
    end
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
