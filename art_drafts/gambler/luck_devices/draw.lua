-- From the project root: Aseprite -b --script art_drafts/gambler/luck_devices/draw.lua
local pc = app.pixelColor
local folder = "art_drafts/gambler/luck_devices/"
local target = "assets/battle/devices/"
local ink = pc.rgba(242,239,233,255)
local jade = pc.rgba(115,202,149,255)
local red = pc.rgba(214,78,103,255)
local field = pc.rgba(17,16,20,255)

local function clover(frame)
  local img = Image(18,18)
  local leaf = {".##.##.", "#######", "#######", ".#####.", "..###..", "...+..."}
  local sway = {0,1,1,0,-1,-1}
  for k=0,3 do
    for y,row in ipairs(leaf) do
      for x=1,#row do
        local mark = row:sub(x,x)
        if mark ~= "." then
          local u,v = x-4,y-8
          for _=1,k do u,v=-v,u end
          if k==0 and y<=4 then u=u+sway[frame] end
          if y<=4 and ((k==3 and (frame==2 or frame==3)) or
            (k==1 and frame==5)) then v=v-1 end
          if k==2 and y<=3 and (frame==3 or frame==4) then u=u-1 end
          img:drawPixel(8+u,8+v,mark=="+" and jade or ink)
        end
      end
    end
  end
  for _,p in ipairs{{8,7},{7,8},{8,8},{9,8},{8,9}} do img:drawPixel(p[1],p[2],jade) end
  for _,p in ipairs{{9,9},{10,10},{11,11},{12,12},{13,13},{13,14},{14,14},{14,15},{15,15}} do
    img:drawPixel(p[1],p[2],jade)
  end
  return img
end

local function evergreen(frame)
  local img = Image(18,18)
  local rim = {
    "......####......",
    "...##.####.##...",
    "..###......###..",
    ".###........###.",
    ".##..........##.",
    "#..............#",
    "##............##",
    "##............##",
  }
  for y,row in ipairs(rim) do
    for x=1,#row do
      if row:sub(x,x)=="#" then
        img:drawPixel(x,y,ink)
        img:drawPixel(x,17-y,ink)
      end
    end
  end
  local tree = {2,4,6,2,6,8,2,2}
  local height = ({7,6,5,4,3,2})[frame]
  for y,n in ipairs(tree) do
    for x=9-n/2,8+n/2 do
      local light = y==height or y==height-1
      img:drawPixel(x,y+4,light and jade or ink)
    end
  end
  return img
end

local function hunters_tag(frame)
  local img = Image(18,18)
  local tag = {
    "........######..",
    ".......########.",
    "......#####..##.",
    ".....######..##.",
    "....###########.",
    "...####.#######.",
    "..###.....####..",
    ".###.......##...",
    "###........##...",
    "##........##....",
    "##.......##.....",
    ".##.....##......",
    "..##...##.......",
    "...##.##........",
    "....###.........",
    ".....#..........",
  }
  for y,row in ipairs(tag) do
    for x=1,#row do if row:sub(x,x)=="#" then img:drawPixel(x,y,ink) end end
  end
  for dy=-2,2 do
    for dx=-2,2 do
      local r=math.abs(dx)+math.abs(dy)
      if r<=2 and (r==2 or frame~=1) then
        local light=(frame==2 and r==0) or (frame==3 and r<=1) or
          (frame==4 and r==2) or (frame==5 and r==1)
        img:drawPixel(7+dx,9+dy,light and ink or red)
      end
    end
  end
  return img
end

local devices = {
  {"clover",clover,{400,220,280,360,230,310}},
  {"evergreen",evergreen,{740,170,170,170,170,380}},
  {"hunters_tag",hunters_tag,{870,160,170,100,200,300}},
}
local function paste(dest,im,left,top,s)
  for it in im:pixels() do
    if pc.rgbaA(it())>0 then
      for v=0,s-1 do for u=0,s-1 do dest:drawPixel(left+it.x*s+u,top+it.y*s+v,it()) end end
    end
  end
end

local function addFrame(sprite,im,duration)
  if #sprite.frames>1 or not sprite.cels[1].image:isEmpty() then
    sprite:newEmptyFrame()
  end
  local f=sprite.frames[#sprite.frames]
  f.duration=duration/1000
  local layer=sprite.layers[1]
  if layer:cel(f) then layer:cel(f).image=im else sprite:newCel(layer,f,im) end
end

local cuts = {[0]=true,[1800]=true}
for i,d in ipairs(devices) do
  local sprite = Sprite(18,18)
  sprite.layers[1].name = d[1]
  local sheet = Image(108,18)
  local t = 0
  d.frames = {}
  for j,ms in ipairs(d[3]) do
    local frame = d[2](j)
    addFrame(sprite,frame,ms)
    paste(sheet,frame,(j-1)*18,0,1)
    t=t+ms
    cuts[t]=true
    d.frames[j]={untilMs=t,image=frame}
  end
  assert(t==1800)
  local file="gambler_"..d[1]
  sprite:saveAs(folder..file..".aseprite")
  sheet:saveAs(target..file..".png")
  sprite:close()
end
local steps={}
for t in pairs(cuts) do steps[#steps+1]=t end
table.sort(steps)
local function backdrop(w,h)
  local b=Image(w,h)
  b:clear(field)
  return b
end
local preview=Sprite(510,224)
for j=1,#steps-1 do
  local canvas=backdrop(510,224)
  for i,d in ipairs(devices) do
    for _,f in ipairs(d.frames) do
      if f.untilMs>steps[j] then
        paste(canvas,f.image,13+(i-1)*170,12,8)
        paste(canvas,f.image,67+(i-1)*170,170,2)
        break
      end
    end
  end
  addFrame(preview,canvas,steps[j+1]-steps[j])
end
preview:saveCopyAs(folder.."preview.gif")
preview:close()
local compare=backdrop(756,396)
for i,d in ipairs(devices) do
  for j,f in ipairs(d.frames) do paste(compare,f.image,9+126*(j-1),12+126*(i-1),6) end
end
compare:saveAs(folder.."frames.png")
