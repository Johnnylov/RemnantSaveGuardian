-- Optional short-range fallback for clients without a usable navigation mesh.
-- Time-sliced A* over support points. Test each edge against local collision,
-- never move the pawn, invoke a server function, or draw an incomplete route.
local Walk={}
local pitch=90
local offsets={{1,0},{1,1},{1,-1},{0,1},{0,-1},{-1,1},{-1,-1},{-1,0}}
local function distance(a,b)
    return math.sqrt((a.X-b.X)^2+(a.Y-b.Y)^2)
end
local function cell(i,j) return i.."|"..j end

function Walk.begin(start,goal)
    local d=distance(start,goal)
    if d<110 or d>5500 or math.abs(start.Z-goal.Z)>750 then return end
    local origin={i=0,j=0,p=start,cost=0,score=0}
    return {start=start,goal=goal,dx=(goal.X-start.X)/d,dy=(goal.Y-start.Y)/d,
        queue={origin},seen={},tries=0}
end

local function expand(s,n)
    for _,offset in ipairs(offsets) do
        local i,j=n.i+offset[1],n.j+offset[2]
        local k=cell(i,j)
        if not s.seen[k] then
            local p={X=s.start.X+pitch*(i*s.dx-j*s.dy),Y=s.start.Y+pitch*(i*s.dy+j*s.dx),Z=n.p.Z}
            local cost=n.cost+distance(n.p,p)
            local h=distance(p,s.goal)
            if cost+h<distance(s.start,s.goal)+2200 then
                s.queue[#s.queue+1]={i=i,j=j,p=p,prev=n,cost=cost,score=cost+1.25*h}
            end
        end
    end
end

function Walk.step(s,support,clear,budget)
    while budget>0 and #s.queue>0 and s.tries<230 do
        local idx=1
        for j=2,#s.queue do if s.queue[j].score<s.queue[idx].score then idx=j end end
        local node=s.queue[idx]
        s.queue[idx]=s.queue[#s.queue]
        s.queue[#s.queue]=nil
        local k=cell(node.i,node.j)
        if not s.seen[k] then
            budget=budget-1
            s.tries=s.tries+1
            local prev=node.prev and node.prev.p
            local z=support(node.p,prev)
            if z and math.abs(z-node.p.Z)<=(prev and 48 or 145) then
                node.p.Z=z
                if not prev or clear(prev,node.p) then
                    s.seen[k]=true
                    local goal=s.goal
                    if distance(node.p,goal)<=55 and math.abs(node.p.Z-goal.Z)<=125 then
                        local path={}
                        repeat
                            table.insert(path,1,node.p)
                            node=node.prev
                        until not node
                        s.points=path
                        s.finished=true
                        return
                    end
                    expand(s,node)
                end
            end
        end
    end
    if #s.queue==0 or s.tries>=230 then s.finished=true end
end

local blank={R=0,G=0,B=0,A=0}
local function lift(v,h) return {X=v.X,Y=v.Y,Z=v.Z+h} end
local function advance(s,pawn)
    local lib=StaticFindObject("/Script/Engine.Default__KismetSystemLibrary")
    if not lib or not lib:IsValid() then s.finished=true; return end
    local function support(p,prev)
        local hit={}
        local found=lib:LineTraceSingle(pawn,lift(p,prev and 58 or 4),lift(p,prev and -58 or -145),
            0,false,{},0,hit,true,blank,blank,0)
        if found==true and not hit.bStartPenetrating and hit.ImpactNormal.Z>=0.71 then return hit.ImpactPoint.Z end
    end
    local function clear(a,b)
        local middle={X=(a.X+b.X)/2,Y=(a.Y+b.Y)/2,Z=(a.Z+b.Z)/2}
        local floor=support(middle,true)
        if not floor or math.abs(middle.Z-floor)>45 then return false end
        local hit={}
        local blocked=lib:CapsuleTraceSingle(pawn,lift(a,96),lift(b,96),34,70,
            0,false,{},0,hit,true,blank,blank,0)
        return blocked==false
    end
    Walk.step(s,support,clear,7)
end

-- Keep only Lua points between callbacks. Re-use a completed path for a
-- short time if the player is still on it and the target has not changed.
local search
function Walk.reset() search=nil end
function Walk.update(key,player,pin,pawn)
    local now=os.time()
    if not search or search.key~=key or distance(search.goal,pin)>25 or math.abs(search.goal.Z-pin.Z)>25
        or now-search.time>=3 then
        search=Walk.begin(player,pin)
        if not search then return end
        search.key,search.time=key,now
    end
    if not search.finished then
        local ok=pcall(advance,search,pawn)
        if not ok then search.finished=true end
    end
    if search.points then
        local first,best=nil,115
        for i,p in ipairs(search.points) do
            local d=distance(player,p)
            if d<=best and math.abs(player.Z-p.Z)<=145 then first,best=i,d end
        end
        if first and first<#search.points then
            local tail={}
            for i=first,#search.points do tail[#tail+1]=search.points[i] end
            return tail
        end
        search=nil
    elseif distance(search.start,player)>300 then search=nil end
end
return Walk
