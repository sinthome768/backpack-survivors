-- Run from the project root with Aseprite -b --script art_drafts/gambler/research.lua
local designs = {
  {"evergreen", "长青筹码", [[
.....####.....
..##.####.##..
.###......###.
.##...##...##.
#....####....#
##..######..##
##...####...##
##..######..##
##.########.##
#.....##.....#
.##...##...##.
.###......###.
..##.####.##..
.....####.....
]]},
  {"hunters_tag", "猎运签", [[
......#######.
.....#########
....####...###
...#####...###
..#######.####
.####.#######.
####...#####..
###.....###...
##.......#....
###.....##....
.###...##.....
..###.##......
...####.......
....##........
]]},
  {"last_chance", "死里逃生", [[
......##......
....##..##....
..##......##..
.#....##....#.
.############.
#..##....##..#
#..#......#..#
#.#..#..#..#.#
#.#..####..#.#
##....##....##
.#..........#.
..####..####..
.....####.....
......##......
]]},
  {"fortune", "命运眷顾", [[
......##......
......##...#..
..#..####.###.
..########.#..
...##..##.....
..##....##....
####....####..
####....####..
..##....##....
...##..##.....
.#.########...
###.####..#...
.#...##.......
.....##.......
]]}
}
local white = app.pixelColor.rgba(242,239,233,255)
local preview = Image(80,20)
preview:clear(app.pixelColor.rgba(24,23,26,255))
for i,item in ipairs(designs) do
  local image = Image(16,16)
  local y = 1
  local file = assert(io.open("assets/ui/pixel-svg/gambler/"..item[1]..".svg","w"))
  file:write('<svg xmlns="http://www.w3.org/2000/svg" width="16" height="16" viewBox="0 0 16 16" shape-rendering="crispEdges">\n  <title>'..item[2]..'</title>\n  <g fill="#F2EFE9">\n')
  for row in item[3]:gmatch("[.#]+") do
    assert(#row==14,item[1]..y)
    for x,run in row:gmatch("()(#+)") do
      file:write(('    <rect x="%d" y="%d" width="%d" height="1"/>\n'):format(x,y,#run))
      for a=x,x+#run-1 do image:drawPixel(a,y,white) end
    end
    y=y+1
  end
  assert(y==15)
  file:write("  </g>\n</svg>\n")
  file:close()
  preview:drawImage(image,Point(2+20*(i-1),2))
end
local sprite = Sprite(80,20)
sprite.cels[1].image = preview
sprite:resize(640,160)
sprite:saveCopyAs(".godot/gambler-icons.png")
sprite:close()
