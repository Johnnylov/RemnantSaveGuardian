-- From the repo root: lua tools/MapLinkChecks.lua (Lua 5.4, no game required).
package.path="MapLink/RSGMapLink/Scripts/?.lua;"..package.path
local Route=require("RsgRoute")
local session=string.rep("a",32)
local packet="RSG1\t100\t"..session.."\n"..
    "target\t2\tRing_Test\t戒指\t地宫\t战役\t起点\t开门\n"..
    "zone\t1\t1_Zone\t-15\t起点\t1_exit\t2\t2_Zone\t地宫\t支线\t起点 → 地宫\n"..
    "zone\t2\t2_Zone\t987\t地宫\t\t\t\t\t\t地宫\nend\n"
local req=assert(Route.parse(packet,100))
assert(req.session==session and req.zones[2].name=="地宫")
assert(Route.step(req,1,"1_Zone",-15)=="door")
assert(Route.step(req,2,"2_Zone",987)=="item")
assert(Route.step(req,2,"2_Zone",986)=="world")
assert(Route.step(req,2,"2_Other",987)=="world")
assert(Route.step(req,99,"unknown",0)=="travel")
req.zones[1].nextKey="incorrect"
assert(Route.step(req,1,"1_Zone",-15)=="travel")
assert(not Route.parse(packet,116) and not Route.parse(packet,94))
assert(not Route.parse(packet:sub(1,-3),100) and not Route.parse("",100))
assert(not Route.parse(packet:gsub("Ring_Test","../fake"),100))
assert(not Route.parse(packet:gsub("RSG1","RSG2"),100))
assert(not Route.parse(packet:gsub("2_Zone\t987","2_Zone\t?"),100))
assert(Route.short("隐藏地穴",3)=="隐藏地…" and Route.short("墓居者戒指",5)=="墓居者戒指")
assert(Route.labelWidth("目标 2m")>100)
local tips=assert(Route.parse("RSG1\t100\t"..session.."\ntarget\t0\t\t解谜\t地点\t仅提示\t\t提示\nhint\t第一步\t详情\nend\n",101))
assert(Route.step(tips,10,"else",0)=="puzzle" and tips.hints[1].text=="详情")
assert(not Route.parse("RSG1\t100\t"..session.."\ntarget\t0\t\t解谜\t地点\t仅提示\t\t提示\nend\n",101))
local zero={X=0,Y=0,Z=0}
local p1={X=900,Y=0,Z=0}
local p2={X=0,Y=1400,Z=0}
local first={points={zero,p1},pin=p1,partial=true,preferred=true}
local second={points={zero,p2},pin=p2,partial=false}
assert(Route.betterDoor(zero,Route.betterDoor(zero,nil,first),second)==second)
assert(Route.betterDoor(zero,second,first)==second)
local above={X=900,Y=0,Z=450}
local foot={X=350,Y=0,Z=0}
local top={X=350,Y=0,Z=450}
assert(Route.walkable({zero,foot,p1},zero,p1))
assert(not Route.walkable({zero,p1},zero,above)) -- projected onto the floor below
assert(not Route.walkable({zero,p1},zero,{X=900,Y=0,Z=180}))
assert(not Route.walkable({zero,p1},{X=0,Y=0,Z=300},p1))
assert(not Route.walkable({zero,foot,top,above},zero,above)) -- no vertical shortcuts
assert(not Route.walkable({zero,foot},zero,p1))
assert(Route.walkable({zero,above},zero,above)) -- walkable ramp
assert(not Route.inPickupRange(foot,top))
assert(Route.inPickupRange({X=350,Y=0,Z=545},top))
assert(Route.betterDoor(zero,second,{pin={X=0,Y=0,Z=180},points={}})==second)
local function onFloor(a,b)
    if a.Z==b.Z then return {a,b} end
    return {}
end
local up={a=foot,b=top,direction=1}
local down={a=foot,b=top,direction=2}
local via=assert(Route.ladderPlan(zero,above,{up},onFloor))
assert(via.entry==foot and via.exit==top and via.action=="先上梯" and via.points[2]==foot)
assert(not Route.ladderPlan(above,zero,{up},onFloor))
assert(not Route.ladderPlan(zero,above,{down},onFloor))
assert(Route.ladderPlan(above,zero,{down},onFloor).action=="先下梯")
assert(not Route.ladderPlan(zero,above,{up},function(a,b) if a==zero then return {a,b} end end))
assert(not Route.ladderPlan(zero,above,{up},function(a,b) if b==above then return {a,b} end end))
assert(#Route.ladderPlan(foot,above,{up},onFloor).points==0)
local blind={a={X=200,Y=0,Z=0},b={X=200,Y=0,Z=450},direction=0}
local real=Route.ladderPlan(zero,above,{blind,up},function(a,b)
    if a~=blind.b then return onFloor(a,b) end
end)
assert(real.entry==foot)
local calls=0
local many={}
for i=1,80 do many[i]=blind end
assert(not Route.ladderPlan(zero,above,many,function() calls=calls+1 end))
assert(calls==8)
print("Rejected partial, disconnected, wrong-floor and vertical routes. Directional ladder legs and query budget OK.")
assert(Route.miniLabel("测试",zero,{X=0,Y=0,Z=-1200},12):find("低12m",1,true))
local cx,cy,angle=Route.miniPin(244,244,120,155)
assert(cx==120 and cy==155 and not angle)
local x,y,a=Route.miniPin(244,244,120,1000)
assert(x<122 and y<=208 and a>90)
local _,paddedY=Route.miniPin(244,244,120,1000,nil,nil,true)
assert(paddedY<=188)
local bx,by,bangle=Route.miniPin(244,244,nil,nil,-4,0)
assert(bx==11 and by==122 and math.abs(bangle)==180)
local scale={X=.01,Y=.01,Z=.01}
local function eq(a,b) assert(math.abs(a-b)<.001,("%f != %f"):format(a,b)) end
for _,size in ipairs({{1280,720},{1920,1080},{2560,1440},{3440,1440},{3840,2160}}) do
    local w,h=table.unpack(size)
    local function camera(pitch,yaw,roll,fov)
        return Route.projector(zero,scale,zero,{Pitch=pitch,Yaw=yaw,Roll=roll},fov,w,h)
    end
    local xy=camera(0,0,0,90)
    local x,y=xy({X=200,Y=100,Z=0})
    eq(x,.75*w); eq(y,.5*h)
    assert(not xy({X=-1,Y=0,Z=0}))
    x,y=camera(0,90,0,90)({X=50,Y=200,Z=0})
    eq(x,w*.375); eq(y,h/2)
    x,y=camera(-45,90,0,65)({X=0,Y=300,Z=-300})
    eq(x,w/2); eq(y,h/2)
    x,y=camera(0,0,90,90)({X=200,Y=100,Z=0})
    eq(x,w/2); eq(y,h/2-w/4)
    assert(camera(0,0,0,65)({X=200,Y=100,Z=0})>w*.75)
    local a,b,c,d=Route.clip(-1,500,w+5,500,w,h)
    eq(a,0); eq(c,w); eq(b,500); eq(d,500)
    assert(not Route.clip(-1,3,-5,8,w,h))
    local right,mid=Route.edge(2*w,h*.5,w,h)
    eq(right,.96*w); eq(mid,.5*h)
    local lx,ly=Route.labelPosition(w*.5,h*.5,200,w,h,{{x=w*.5,y=h*.5},{x=w*.85,y=h*.5}},
        {x=.75*w,y=100,h=100})
    assert(lx<w*.5 and ly>0)
end
-- Verify MMO quest-chain protocol rows and zero-truncation CJK wrapping
local mmoPacket="RSG1\t100\t"..session.."\n"..
    "target\t2\tQuest_Item_OrnateLockbox\t华丽锁箱\t红寡妇王庭\t冒险\t红寡妇王庭\t从左楼下积水层\n"..
    "hint\t勿开箱 · 进左楼\t从红寡妇王庭入口进入左侧建筑，沿楼梯向下，跳到积水层。\n"..
    "quest\t鬼魅甲壳\t拾取\t在红寡妇王庭拾取华丽锁箱（勿开箱）\n"..
    "warn\t切勿用钥匙开锁箱！保留完整锁箱回红王座交给女皇。\n"..
    "stage\tactive\t1\t拾取「华丽锁箱」（勿开箱）\t红寡妇王庭\n"..
    "stage\ttodo\t2\t交完整锁箱换「红鹿魔符」\t红王座\n"..
    "entrance\t从海岸起点走时先穿过棉花炉。\n"..
    "zone\t2\tWidowsCourt\t987\t红寡妇王庭\t\t\t\t\t\t红寡妇王庭\nend\n"
local mmo=assert(Route.parse(mmoPacket,100))
assert(mmo.quest and mmo.quest.title=="鬼魅甲壳" and mmo.quest.verb=="拾取")
assert(#mmo.warns==1 and mmo.warns[1]:find("切勿用钥匙开锁箱",1,true))
assert(#mmo.stages==2 and mmo.stages[1].state=="active" and mmo.stages[2].place=="红王座")
assert(mmo.entrance and mmo.entrance:find("棉花炉",1,true))
assert(not Route.parse(mmoPacket:gsub("stage\tactive","stage\tbadstate"),100))
local longText="从红寡妇王庭入口进入左侧建筑，沿楼梯向下跳到积水层，找到稀有宝箱后穿过旁边假墙进电梯间。"
local wrapped=Route.wrap(longText,24)
assert(#wrapped>=3 and table.concat(wrapped)==longText,"Route.wrap must never drop characters")
assert(Route.distanceText(zero,{X=4200,Y=0,Z=600})=="42m · 高6m")
assert(Route.distanceText(zero,{X=1500,Y=0,Z=0})=="15m · 同层")
print("MapLink protocol, stale data, world identity, Unicode, MMO quest chain, CJK wrap, projection, clipping, labels and edges OK.")
