-- Visitor navigation. All data comes from this client's current scene and the
-- text-only recipe sent by its own manager. No saved zone IDs or host RPCs.
local Guest={}
local function valid(x) return x and x:IsValid() end
local function split(text,delimiter)
    local rows={}
    for v in (text..delimiter):gmatch("([^"..delimiter.."]*)"..delimiter) do rows[#rows+1]=v end
    return rows
end
local function number(v,max)
    if not v or not v:match("^%d+$") then return end
    local n=tonumber(v)
    if n and n<=max then return n end
end

local prefixes={Weapon=true,Ring=true,Amulet=true,Mod=true,Armor=true,Item=true,Trait=true,Relic=true,
    Material=true,MetaGem=true,Quest=true}
function Guest.parse(data,now)
    if not data or #data>131072 or data:sub(-5)~="\nend\n" or data:find("[%z\r]") or not utf8.len(data) then return end
    local nodes,session,choice={},nil,nil
    local n=0
    for row in data:sub(1,-5):gmatch("[^\n]+") do
        n=n+1
        if #row>1400 or n>800 then return end
        local f=split(row,"\t")
        if n==1 then
            local t=tonumber(f[2])
            if #f~=3 or f[1]~="RSGG1" or not t or t<now-15 or t>now+5 or #f[3]~=32 or not f[3]:match("^%x+$") then return end
            session=f[3]
        elseif n==2 then
            if f[1]~="follow" or #f~=2 then return end
            choice=number(f[2],64)
        elseif f[1]=="node" and #f==11 then
            local i=number(f[2],64)
            local qty=number(f[10],99)
            if i~=#nodes+1 or not qty or qty==0 or #f[3]==0 or #f[3]>180 or #f[6]>240 or #f[7]>180 or #f[11]>48 or
                (f[4]~="pickup" and f[4]~="action" and f[4]~="hint") or (f[8]~="any" and f[8]~="all") then return end
            local node={id=i,title=f[3],kind=f[4],classes={},en=f[6],zh=f[7],either=f[8]=="any",
                needs={},qty=qty,verb=f[11],hints={},warns={}}
            if f[5]~="" then
                for _,key in ipairs(split(f[5],",")) do
                    if #key>128 or #node.classes>=6 or not prefixes[key:match("^(%a+)_")] or
                        not key:match("^[%w_]+$") then return end
                    node.classes[#node.classes+1]=key
                end
            elseif node.kind~="hint" then return end
            if f[9]~="" then
                for _,v in ipairs(split(f[9],",")) do
                    local child=number(v,i-1)
                    if not child or child<1 or #node.needs>=32 then return end
                    node.needs[#node.needs+1]=child
                end
            end
            nodes[i]=node
        elseif f[1]=="hint" and #f==4 and #nodes>0 and number(f[2],64)==#nodes then
            local list=nodes[#nodes].hints
            if #list>=10 or #f[3]>120 or #f[4]>500 then return end
            list[#list+1]={short=f[3],text=f[4]}
        elseif f[1]=="warn" and #f==3 and #nodes>0 and number(f[2],64)==#nodes then
            local list=nodes[#nodes].warns
            if #list>=2 or #f[3]>360 then return end
            list[#list+1]=f[3]
        else return end
    end
    if not session or not choice or #nodes==0 or choice>#nodes then return end
    return {guest=true,session=session,nodes=nodes,choice=choice,title=nodes[#nodes].title,mode="联机队员"}
end

local function norm(v)
    return (v or ""):lower():gsub("’",""):gsub("[%s%p]",""):gsub("^the","")
end
local function matches(node,z)
    local name=norm(z.name)
    return name~="" and (name==norm(node.zh) or name==norm(node.en))
end

-- Read only class names and counts relevant to the recipe, never retain UObjects.
local function inventory(component,wanted)
    if not valid(component) then return end
    local list=component.Items
    if #list>4096 then return end
    local counts={}
    list:ForEach(function(_,ref)
        local row=ref:get()
        local bp=row.ItemBP
        if not valid(bp) then return end
        local key=bp:GetFName():ToString():gsub("_C$","")
        if wanted[key] then
            local data=row.InstanceData
            local quantity=valid(data) and tonumber(data.Quantity) or 1
            counts[key]=(counts[key] or 0)+math.max(0,quantity)
        end
    end)
    return counts
end

local function heldItems(pc,zone,nodes)
    local wanted={}
    for _,node in ipairs(nodes) do
        for _,c in ipairs(node.classes) do wanted[c]=true end
    end
    local have={}
    local function read(fn)
        local ok,bag=pcall(function() return inventory(fn(),wanted) end)
        if ok and bag then
            for k,v in pairs(bag) do have[k]=math.max(v,have[k] or 0) end
            return true
        end
        return false
    end
    local gearKnown=read(function() return pc:GetPlayerInventory() end)
    local questsKnown=read(function()
        local q=zone:GetQuest()
        if not valid(q) then return end
        local root=q:GetRootQuest()
        if not valid(root) then root=q end
        if root.SlotID~=zone.SlotID then return end
        return root:GetQuestInventory()
    end)
    return have,gearKnown,questsKnown
end

local function name(v)
    return v and v:ToString() or ""
end
local function zoneRow(z)
    local key=name(z.NameID)
    if key=="" or key=="None" then return end
    local row={key=key,name=name(z.Label),edges={}}
    local links=z.ZoneLinks
    if #links>512 then return end
    links:ForEach(function(_,ref)
        local v=ref:get()
        if tonumber(v.Type)~=0 or v.IsDisabled~=false or v.ZoneID~=z.ID then return end
        local dest=name(v.DestinationZone)
        if dest~="" and dest~="None" and dest~=key then
            row.edges[#row.edges+1]={to=dest,door=name(v.NameID),main=v.IsMainPath}
        end
    end)
    return row
end

-- Resolve actors in the current world/slot only. A leftover lobby, a different
-- adventure or a duplicate zone key cannot be used as an intermediate hop.
local function visibleZones(pc,zone)
    local rooms={}
    local function include(z)
        if not valid(z) or z.SlotID~=zone.SlotID then return end
        local ok,row=pcall(zoneRow,z)
        if ok and row then
            if rooms[row.key]~=nil then rooms[row.key]=false else rooms[row.key]=row end
        end
    end
    local ok=pcall(function()
        local lib=StaticFindObject("/Script/Remnant.Default__ZoneManager")
        local manager=lib:GetInstance(pc)
        if not valid(manager) then return end
        local list=manager.Zones
        if #list>512 then return end
        list:ForEach(function(_,ref) include(ref:get()) end)
    end)
    local key=name(zone.NameID)
    if not ok or rooms[key]==nil then
        rooms={}
        pcall(function()
            local world=pc:GetWorld():GetFullName()
            for _,z in ipairs(FindAllOf("ZoneActor") or {}) do
                if valid(z) and z:GetWorld():GetFullName()==world then include(z) end
            end
        end)
    end
    if rooms[key]==nil then include(zone) end
    return rooms
end

-- A directed path through replicated exits. Area hints are only accepted for
-- unambiguous, exact localized or English labels, never fuzzy partial matches.
function Guest.path(rooms,start,node)
    if not rooms[start] then return end
    local goal
    for key,z in pairs(rooms) do
        if z and matches(node,z) then
            if goal then return end
            goal=key
        end
    end
    if not goal then return end
    if goal==start then return {here=true,name=rooms[start].name} end
    local queue,prev={start},{[start]={}}
    local front=1
    while front<=#queue and not prev[goal] do
        local cur=queue[front]
        front=front+1
        for _,edge in ipairs(rooms[cur].edges) do
            if rooms[edge.to] and not prev[edge.to] then
                prev[edge.to]={from=cur,edge=edge}
                queue[#queue+1]=edge.to
            end
        end
    end
    if not prev[goal] then return end
    local labels={}
    local function label(key)
        local text=rooms[key].name
        return text~="" and text or "未命名区域"
    end
    local k=goal
    while k~=start do
        table.insert(labels,1,label(k))
        local hop=prev[k]
        if hop.from==start then
            return {nextKey=k,nextName=label(k),door=hop.edge.door,kind=hop.edge.main and "主线" or "过图",
                path=label(start).." → "..table.concat(labels," → ")}
        end
        k=hop.from
    end
end

function Guest.choose(request,have,rooms,start)
    local nodes=request.nodes
    local held={}
    for id,node in ipairs(nodes) do
        for _,key in ipairs(node.classes) do
            if (have[key] or 0)>=node.qty then held[id]=true; break end
        end
    end
    if request.choice>0 then return request.choice,held end
    local pending={}
    for id,node in ipairs(nodes) do
        if not held[id] then
            local first,alternative,satisfied
            for _,child in ipairs(node.needs) do
                if held[child] then satisfied=true
                elseif pending[child] then
                    local index=pending[child]
                    first=first or index
                    if node.either then
                        local path=Guest.path(rooms,start,nodes[index])
                        if path and (not alternative or path.here) then alternative=index end
                    end
                end
            end
            if node.either and satisfied then pending[id]=id
            else pending[id]=alternative or first or id end
        end
    end
    return pending[#nodes] or #nodes,held
end

-- No zone history survives a controller/room change. Even on the same zone,
-- re-read the live bags and the directed graph periodically, not every frame.
local snapshot
function Guest.reset() snapshot=nil end
function Guest.resolve(request,pc,zone,key)
    local now=os.time()
    if snapshot and snapshot.key==key and snapshot.time==now then return snapshot end
    local start=name(zone.NameID)
    local rooms=visibleZones(pc,zone)
    local have,gearKnown,questsKnown=heldItems(pc,zone,request.nodes)
    local i,done=Guest.choose(request,have,rooms,start)
    local node,goal=request.nodes[i],request.nodes[#request.nodes]
    local current=rooms[start] and rooms[start].name or ""
    local route=Guest.path(rooms,start,node)
    local stages={}
    for j,step in ipairs(request.nodes) do
        if #request.nodes<=7 or math.abs(j-i)<=2 or j==#request.nodes then
            stages[#stages+1]={state=done[j] and "done" or j==i and "active" or "todo",
                num=tostring(j),title=step.title,place=step.zh}
        end
    end
    local label=node.zh~="" and node.zh or "待定位"
    local q={guest=true,session=request.session,title=node.title,mode=request.mode,goal=label,
        quest={title=goal.title,verb=node.verb,summary=node.hints[1] and node.hints[1].text},
        stages=stages,hints=node.hints,warns=node.warns,hint=node.hints[1] and node.hints[1].text or ""}
    local isQuest=(node.classes[1] or ""):match("^Quest_")~=nil
    snapshot={key=key,time=now,index=i,count=#request.nodes,node=node,route=route,request=q,
        known=(isQuest and questsKnown) or (not isQuest and gearKnown),
        current=current~="" and current or "当前区域",owned=done[i] and request.choice==0 or false}
    return snapshot
end
return Guest
