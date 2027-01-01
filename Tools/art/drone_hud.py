"""Render transparent camera UI with pycairo, from the project root."""
import cairo
from math import pi,cos,sin
for mini in (False,True):
    surface=cairo.ImageSurface(cairo.FORMAT_ARGB32,1792,1008)
    c=cairo.Context(surface)
    c.scale(4/3,4/3)
    c.translate(672,378)
    c.set_line_cap(cairo.LINE_CAP_ROUND)
    c.set_line_join(cairo.LINE_JOIN_ROUND)
    light=(0,.83,1) if mini else (0,1,.52)
    def stroke(width=2,on=False):
        layers=[(width+5,(.01,.02,.04),.88),(width,(1,1,1),.98)]
        if on:layers=[(width+i,light,a) for i,a in [(29,.045),(19,.09),(11,.15),(5,.28),(0,.98)]]
        for w,rgb,a in layers:
            c.set_source_rgba(*rgb,a);c.set_line_width(w);c.stroke_preserve()
        c.new_path()
    def line(*pts):
        c.move_to(*pts[0])
        for p in pts[1:]:c.line_to(*p)
    def corner(r,l):
        line((r-l,r),(r,r),(r,r-l))
    def arc(r,a,b):
        c.new_sub_path();c.arc(0,0,r,a*pi/180,b*pi/180)
    def tag(x,y,label):
        c.save();c.translate(x,y)
        c.select_font_face('DejaVu Sans',0,1);c.set_font_size(15)
        w=c.text_extents(label)[2]
        c.rectangle(-w/2-11,-15,w+22,30);c.set_source_rgba(.02,.03,.05,.78);c.fill_preserve();stroke(1)
        c.set_source_rgb(1,1,1);c.move_to(-w/2,5);c.show_text(label);c.restore()
    for x in (-1,1):
        for y in (-1,1):
            c.save();c.scale(x,y)
            if mini:
                line((0,342),(615,342));c.arc_negative(615,321,21,pi/2,0)
                c.line_to(636,0);line((588,327),(620,327),(620,296))
                for i in range(29):line((i*8,342),(i*8,342-(16 if i%5==0 else 8)))
            else:
                line((306,267),(381,342),(614,342),(636,320),(636,47),(596,7))
                line((583,326),(608,326),(622,312),(622,287))
                line((534,356),(534,326));line((620,234),(650,234))
            for i in range(20):line((635,115+i*6),(625-(i%5==0)*9,115+i*6))
            stroke()
            if mini:
                arc(168,3,42);arc(168,48,87);arc(180,17,68)
                for i in range(1,39):
                    a=i*pi/80;r=134 if i%5==0 else 140
                    line((r*cos(a),r*sin(a)),(147*cos(a),147*sin(a)))
                line((72,72),(94,94));line((149,149),(131,131));corner(42,18);stroke()
                corner(42,17);stroke(2,True)
            else:
                corner(140,60);corner(77,27);corner(57,18);corner(20,11);arc(346,3,40);stroke()
                corner(126,39);corner(39,18);arc(367,0,42);stroke(5,True)
            c.restore()
    for i in range(4):
        c.save();c.rotate(i*pi/2)
        line((61 if mini else 48,0),(196 if mini else 178,0))
        if not mini:
            for j in range(4):line((76+j*16,-10),(76+j*16,10))
        stroke(3);c.restore()
    for i in range(-10,11):line((i*14,-306),(i*14,-296+(i%5==0)*6))
    stroke()
    line((0,-300),(0,-282));stroke(4,True)
    if mini:
        arc(20,0,360);stroke(3,True)
        for s in [-1,1]:
            line((s*538,-198),(s*538,198))
            for j in range(-29,30):line((s*538,j*6),(s*(529-(j%5==0)*9),j*6))
            stroke(1.6)
        line((499,0),(548,0));line((-499,0),(-548,0));stroke(3,True)
    else:
        for i in range(-34,35):
            a=pi+i*.019
            line((327*cos(a),327*sin(a)),((316-10*(i%5==0))*cos(a),(316-10*(i%5==0))*sin(a)))
        line((285,-117),(285,117))
        for i in range(-15,16):line((300,8*i),(309+6*(i%5==0),8*i))
        stroke(2);line((285,0),(285,115));line((-374,0),(-323,0));stroke(4,True)
    arc(2,0,360);stroke(5,True)
    tag(-535,-282,'CAM 02' if mini else 'CAM 01');tag(535,-282,'FPV')
    tag(0,276,'MINI DRONE' if mini else 'UAV')
    surface.write_to_png('Assets/Resources/CameraArt/'+('MiniDroneCyan' if mini else 'WhiteDroneGreen')+'.png')
