-- From project root: Aseprite -b --script art_drafts/gambler/devices/draw.lua
local folder = "art_drafts/gambler/devices/"
local icons = dofile("art_drafts/gambler/icons.lua")
local rgba = app.pixelColor.rgba
local W = rgba(242,239,233,255)
local devices, img, ink = {}, nil, nil
local function px(x,y,c)
  assert(x>=0 and x<18 and y>=0 and y<18, x..","..y)
  img:drawPixel(x,y,c or W)
end
local function bar(x,y,w,h,c)
  for j=y,y+h-1 do for i=x,x+w-1 do px(i,j,c) end end
end
local function stamp(x,y,rows)
  for j,row in ipairs(rows) do
    for i=1,#row do
      local ch=row:sub(i,i)
      if ch=="#" then px(x+i-1,y+j-1)
      elseif ch=="+" then px(x+i-1,y+j-1,ink) end
    end
  end
end
local function device(name,r,g,b,draw)
  local frames={}
  local accent=rgba(r,g,b,255)
  local spr=Sprite(18,18)
  local sheet=Image(126,18)
  local layer=spr.layers[1]
  layer.name=icons[name][1]
  local pal=Palette(3)
  pal:setColor(0,Color(0,0,0,0))
  pal:setColor(1,Color(242,239,233))
  pal:setColor(2,Color(r,g,b))
  spr:setPalette(pal)
  for f=0,6 do
    img=Image(18,18)
    ink=f==0 and W or accent
    draw(f)
    frames[f]=img
    sheet:drawImage(img,Point(18*f,0))
    if f==0 then spr.cels[1].image=img
    else spr:newCel(layer,spr:newEmptyFrame(),img,Point(0,0)) end
    spr.frames[f+1].duration=0.18
  end
  spr:newTag(1,1).name="idle"
  spr:newTag(2,7).name="work"
  spr:saveAs(folder..name..".aseprite")
  sheet:saveAs("assets/battle/devices/gambler_"..name..".png")
  spr:close()
  devices[#devices+1]={name=name,frames=frames}
end

-- Anvil and sliding ram. The split casing stays anchored to the runners.
device("impact",191,144,104,function(f)
  local x=({6,5,7,9,8,7})[f] or 6
  stamp(1,4,{".###","####","##.#","##.#","##.#","##.#","####",".###"})
  bar(5,7,x-4,2)
  stamp(x,4,{".#","###","##+#","##++#","##++#","##+#","###",".#"})
  stamp(3,12,{"##....##","##########","#........#","###....###"})
  if f==3 or f==4 then
    stamp(13,2,{"+..+","+.++","..+","","+..+","...+","...+","...+","","+.+","+.++","...+"})
  else
    local dx=f==5 and 1 or 0
    stamp(12+dx,3,{".++",".+",".","..++","..++","","..++","..++","",".+","..+"})
  end
end)

-- A split porcelain brazier. Flame tips change direction without shifting the bowl.
device("ghost_flame",120,169,202,function(f)
  stamp(2,10,{"##..........##",".############.","..##......##..","...########...","....##..##....","..##########..",".###......###."})
  local a=({0,-1,-1,0,1,1})[f] or 0
  local h=({2,1,0,1,1,2})[f] or 1
  stamp(7+a,h,{"..##",".##","###","####","####"})
  stamp(3,5,{"....####....","#..######..#","#########.##","###..++..###","##..++++..##",".##.++++.##.","..##.++.##.."})
  if f>0 then
    stamp(7+a,({7,6,5,6,6,7})[f],{".+","++","+++"})
    if f==2 or f==3 then stamp(3,3,{"#","##"})
    elseif f==5 or f==6 then stamp(13,3,{".#","##"}) end
  end
end)

-- A diagonal needle travelling through a slotted guide.
device("execution",192,121,115,function(f)
  local d=({0,-1,0,2,1,0})[f] or 0
  stamp(3-d,2+d,{".........###","........##.##",".......##..##",".......##.##","......#####",".....####","....###","...###","..###",".+++", "++","+"})
  stamp(3,12,{"...##..##","....####","...######","############","###......###"})
  stamp(2,9,{"##",".##","..##"})
  stamp(8,9,{"....##","...##","..##"})
  if f==1 or f==2 then stamp(3,2,{"..+","..+","+++++","..+","..+"})
  elseif f==3 or f==5 then stamp(4,3,{".+","+++",".+"})
  elseif f==4 then stamp(1,14,{"+.+","+.."}) end
end)

-- Two open gates with a pulse running through them.
device("piercing",131,181,173,function(f)
  for _,x in ipairs({2,7}) do
    stamp(x,2,{"..###",".##..","##...","##...","##...","","","","","##...","##...",".##..","..###"})
    bar(x+2,15,3,1)
  end
  stamp(1,4,{"...........##","............##",".............##","################","################",".............##","............##","...........##"})
  if f>0 then
    local x=({1,4,7,10,13,15})[f]
    bar(x,7,math.min(17-x,3),2,ink)
    if f==2 or f==4 then bar(x-2,5,2,2,ink) bar(x-2,11,2,2,ink) end
  end
end)

-- Aperture and focus jaws. The central diamond locks onto a red pin.
device("mark",193,118,118,function(f)
  local d=({0,1,2,2,1,0})[f] or 0
  stamp(3,2,{".....##","....####","...##..##","..##....##",".##......##","##...++...##","##...++...##",".##......##","..##....##","...##..##","....####",".....##"})
  for _,x in ipairs({1+d,16-d}) do
    local dir=x<9 and 1 or -1
    for _,y in ipairs({1+d,14-d}) do
      local v=y<8 and 1 or -1
      for i=0,2 do px(x+i*dir,y) px(x,y+i*v) end
    end
  end
  if f==3 or f==4 then stamp(7,6,{".++.","++++","++++",".++."})
  elseif f==2 or f==5 then bar(8,6,2,4,ink) end
  if f==4 then bar(8,5,2,1,ink) bar(8,10,2,1,ink) end
  if f==5 or f==6 then bar(7,7,4,2,ink) end
  stamp(4,14,{"...####...","..######..","####..####"})
end)

-- Four claw pairs close around the suspended bead.
device("gather",161,149,180,function(f)
  local d=({0,1,2,2,1,0})[f] or 0
  for k=0,3 do
    local function turn(x,y,c)
      for j=1,k do x,y=17-y,x end
      px(x,y,c)
    end
    for y,row in ipairs({"##....##",".##..##.","..####..","...++..."}) do
      for x=1,#row do
        local ch=row:sub(x,x)
        if ch~="." then turn(4+x,d+y,ch=="+" and ink or W) end
      end
    end
  end
  if f==1 or f==6 then bar(8,8,2,2,ink)
  else stamp(7,7,{".++.","++++","++++",".++."}) end
  if f>=4 then bar(8,8,2,2) end
end)

-- A notched poker chip turns around a fixed shield embossing.
device("shield",133,174,159,function(f)
  stamp(1,1,{".....##..##.....","...##########...","..###......###..",".###........###.",".##..........##.","##............##","##............##",".#............#.",".#............#.","##............##","##............##",".##..........##.",".###........###.","..###......###..","...##########...",".....##..##....."})
  stamp(5,5,{"...##...","########","##....##","##....##","##....##",".#+..+#.","..++++..","...++..."})
  local points={{8,1},{10,1},{12,2},{13,3},{14,4},{15,6}}
  if f==0 then return end
  local x,y=table.unpack(points[f])
  for i=1,4 do
    bar(x,y,2,2,ink)
    x,y=16-y,x
  end
  if f==3 or f==4 then bar(8,8,2,3,ink) end
end)

-- Twin ratchets chase the lightning-shaped spring around the hub.
device("quick_reload",195,165,115,function(f)
  stamp(1,1,{".....#####","...#######","..###.........#",".###.........##",".##.........###","##.........####","##","##","..............##","..............##","####.........##","###.........###","##.........###","#........####","......#####"})
  stamp(5,4,{"....+++","...+++","..+++","..+++++","+++++++","...+++","..+++",".++"})
  if f==0 then return end
  local track={{1,7},{2,5},{3,4},{4,3},{6,2},{8,1}}
  local x,y=table.unpack(track[f])
  bar(x,y,2,2,ink) bar(16-x,15-y,2,2,ink)
end)

-- A divided waveform display. The two peaks pulse out of phase.
device("interrupt",178,142,154,function(f)
  stamp(1,2,{".#####....#####.","##............##","#..............#","#..............#","","","","","#..............#","#..............#","##............##",".#####....#####.","......####......","....########...."})
  local h=({2,3,4,2,1,1})[f] or 3
  local k=({1,1,2,3,4,2})[f] or 3
  bar(1,8,3,1) bar(4,8-h+1,1,h) bar(5,8-h,2,2) bar(6,8-h+1,1,h)
  bar(14,8,3,1) bar(13,8,1,k) bar(11,8+k-1,2,2) bar(11,8,1,k)
  for i=0,12 do local x=12-math.floor(i*0.6) bar(x,2+i,2,1,ink) end
end)

-- A punched payout slip lifts from a double-lipped counter.
device("bounty",206,176,105,function(f)
  local y=({3,2,1,1,2,3})[f] or 2
  stamp(1,y,{".##############.","##.........#..##","#....+++......##","#...++.++..#..##",".#.++...++....#.","..++...++..#.#..",".#.++.++......#.","##..+++....#..##","##............##",".##############."})
  stamp(3,13,{"##........##","############","#..........#","############"})
  if f==3 then stamp(13,1,{".+","+++",".+"}) end
  if f==4 then stamp(3,1,{".+","+++",".+"}) end
  if f==5 then bar(8,15,2,1,ink) elseif f==6 then bar(6,15,2,1,ink) end
end)

-- Preview on the mine floor colour. Each device is paired with its shop icon.
local function paste(dst,src,x,y,m)
  for p in src:pixels() do
    if app.pixelColor.rgbaA(p())>0 then
      for j=0,m-1 do for i=0,m-1 do dst:drawPixel(x+p.x*m+i,y+p.y*m+j,p()) end end
    end
  end
end
local preview=Sprite(900,420)
for f=1,6 do
  local canvas=Image(900,420)
  canvas:clear(rgba(17,16,20,255))
  for i,item in ipairs(devices) do
    local x=180*((i-1)%5)
    local y=210*math.floor((i-1)/5)
    img=Image(16,16)
    local j=1
    for row in icons[item.name][2]:gmatch("[^\r\n]+") do stamp(1,j,{row}) j=j+1 end
    paste(canvas,item.frames[f],x+27,y+13,7)
    paste(canvas,img,x+49,y+154,2)
    paste(canvas,item.frames[f],x+95,y+152,2)
  end
  if f==1 then preview.cels[1].image=canvas
  else preview:newCel(preview.layers[1],preview:newEmptyFrame(),canvas,Point(0,0)) end
  preview.frames[f].duration=0.18
end
preview:saveCopyAs(folder.."preview.gif")
preview:close()
