-- Run from the project root: Aseprite -b --script art_drafts/gambler/draw.lua
local base = "art_drafts/gambler/"
local icons = dofile(base.."icons.lua")
local function save(name,contents)
  local f = assert(io.open(name,"wb"))
  f:write(contents); f:close()
end
local function icon(name)
  local rows={}; local item=icons[name]
  for s in item[2]:gmatch("[^\r\n]+") do
    assert(#s==14 and not s:match("[^.#]"),name.." "..s)
    rows[#rows+1]="."..s.."."
  end
  assert(#rows==14)
  local svg={'<svg xmlns="http://www.w3.org/2000/svg" width="16" height="16" viewBox="0 0 16 16" shape-rendering="crispEdges">',
    "  <title>"..item[1].."</title>",'  <g fill="#F2EFE9">'}
  for y,row in ipairs(rows) do
    for x,pixels in row:gmatch("()(#+)") do
      svg[#svg+1]=('    <rect x="%d" y="%d" width="%d" height="1"/>'):format(x-1,y,#pixels)
    end
  end
  save("assets/ui/pixel-svg/gambler/"..name..".svg",table.concat(svg,"\n").."\n  </g>\n</svg>\n")
end
-- Small white masks only. Color, movement and emission live in the Godot scenes.
local masks = {
  impact = {"###"},
  ghost_flame = {".#","##","##"},
  execution = {"....#","...#.","..#..",".#...","#...."},
  piercing = {"######"},
  mark = {"#####",".###.","..#.."},
  gather = {"##"},
  shield = {"#","#","#"},
  quick_reload = {"##","##"},
  interrupt = {"..#",".#.","#.."},
  bounty = {".##.","####","####",".##."}
}
for name,rows in pairs(masks) do
  local img=Image(#rows[1],#rows)
  for y,row in ipairs(rows) do
    for x=1,#row do
      if row:sub(x,x)=="#" then img:drawPixel(x-1,y-1,app.pixelColor.rgba(255,255,255,255)) end
    end
  end
  local sprite=Sprite(img.width,img.height)
  sprite.layers[1].name=name
  sprite.cels[1].image=img
  sprite:saveAs(base.."source/"..name..".aseprite")
  img:saveAs("assets/battle/gambler/"..name..".png")
  sprite:close()
  if app.params.icons=="yes" then icon(name) end
end
