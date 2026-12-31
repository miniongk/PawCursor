using System;
using System.Drawing;
using System.Drawing.Drawing2D;

partial class DesktopCat
{
    readonly Pocket.DesktopGuide guide=Pocket.DesktopGuide.ForDesktop();
    readonly Kitten kitten = new Kitten();
    Cat model;
    int density;

    void EndRenderer()
    {
#if PAW_CARD_LAB
        EndCardTrail();
#endif
        if (model != null)
        {
            model.Dispose();
            model = null;
        }
    }

    Pose Render(Input input, bool paint=true)
    {
        float unit = scale * dpi;
        var frame = new FrameInput
        {
            time = input.time,
            dt = input.dt,
            x = input.pointer.X,
            y = input.pointer.Y,
            width = area.Width,
            height = area.Height,
            unit = unit,
            press = test?input.press:input.raw,
            dragging = input.dragging, precision = input.precision, menu = input.menu,
            leftHeld = input.leftHeld, textPointer=input.textPointer,
            noPointer = input.noPointer, reduced = reducedMotion, caret=caret,
            scroll = input.scroll,
            volume = input.volume,
            toy = input.toy,
            grab = input.grab, canGrab=yarn, obscured=input.obscured, shapeUnavailable=false,
            busy = input.busy,
            reset = input.reset,
            fastRest = test,
            toyReaction = input.toyReaction,
            demo = input.demo
        };

#if PAW_CARD_LAB
        PetLook rider=test?new PetLook():
            CardCloset.Display(DesktopRole.Id,(Outfits.Fitting??Outfits.Saved)[DesktopRole.Id]);
        CardMonitorSpace(rider,ref input,ref frame);
        kitten.CardRider(rider,test||reducedMotion);
#endif
        if(test){frame.animal=coat;kitten.Step(frame);}
        else guide.Cat(kitten,DesktopRole,area,dpi,frame);

#if PAW_CARD_LAB
        StepRestGlow(rider,input,unit);
        if(!paint && trailLayer!=null && (guide.Alpha!=255 || input.reset || input.noPointer ||
            input.dragging || input.menu || input.textPointer || input.obscured))trailLayer.Stop();
#endif
        var pose = new Pose
        {
            state = kitten.state,
            hit = kitten.hit,
            voice = kitten.voice,
            motionCue = kitten.motionCue
        };
        // Keep input, motion and sound cues above live while the classic
        // follower yields to text. Do not build a surface that cannot be seen.
        if(PetHidden)
        {
#if PAW_CARD_LAB
            EndCardTrail();
            // A hidden pose may cross monitors. Do not reuse its last visible
            // edge correction or pointer velocity for the first new silhouette.
            previousModel=0;
            hasTip=false;
            if(model!=null)model.CardRestWalk=false;
#endif
            return pose;
        }
        if(!paint)return pose;
#if PAW_CARD_LAB
        Posture displayed=kitten.pose;
        if(!test && !reducedMotion && Outfits.Fitting==null && (kitten.state=="idle"||kitten.state=="sit"))
            CardManner.Idle(ref displayed,CardCloset.Display(DesktopRole.Id,Outfits.Saved[DesktopRole.Id]).Mark,input.time);
        Point origin=PaintCat(kitten.x,kitten.y,unit,test?coat:DesktopRole.Id,displayed,input.time);
        PlaceMyth(input,unit,ref origin);
        // Particle ink is not part of the pet. A moving raindrop at the
        // stationary pointer must never keep nudging the whole animal.
        // Placement translates the surface as a unit, so DrawDirect's
        // model-to-DIB transform is still correct for this last layer.
        if(model.DeferCardGlow){
            model.DeferCardGlow=false;
            model.DrawCardGlow(bmpGraphics);
        }
        FollowCardTrail(input,unit);
#else
        Point origin=PaintCat(kitten.x,kitten.y,unit,test?coat:DesktopRole.Id,kitten.pose,input.time);
#endif
        if(!test)guide.Mark(bmpGraphics,area.X+origin.X,area.Y+origin.Y);
        pose.origin=new Point(area.X+origin.X, area.Y+origin.Y);

        if (kitten.ball)
        {
            float drawX=(float)(kitten.x-origin.X), drawY=(float)(kitten.y-origin.Y);
            V grip = model.Grip;
            pose.ball = new PointF(drawX + (float)(grip.x * unit), drawY + (float)(grip.y * unit));
        }

        return pose;
    }

    Point PaintCat(double x,double y,float unit,int id,Posture posture,double time)
    {
        int need = unit > 1.85f ? 3 : 2;
        if (model == null || need != density)
        {
            if (model != null)
                model.Dispose();
            model = new Cat(need);
            density = need;
        }

        int ox = (int)Math.Round(x - side * .5);
        int oy = (int)Math.Round(y - side * .7);
        float drawX = (float)(x - ox);
        float drawY = (float)(y - oy);

        ClearDib();
#if PAW_CARD_LAB
        model.CardReduced=reducedMotion;
        model.Preview=!test&&DesktopRole.Kind==Partner.Cat&&DesktopRole.Id==id
            ?(PetLook?)CardCloset.Display(id,(Outfits.Fitting??Outfits.Saved)[id]):null;
        model.CardState=kitten.state;
        model.CardRestWalk=carryRestGlow;
        model.CardSmartTip=SmartTip(x,y,unit);
        model.CardSeconds=kitten.CardSeconds;
        model.DeferCardGlow=model.Preview.HasValue&&model.Preview.Value.CardAura!=0&&
            model.CardSeconds<0&&guide.KeepClear&&DesktopRole.Spot==Partner.Classic;
        var room=cardPanels!=null&&!cardPanels.Staggered?area:panelWork;
        // DrawDirect has not loaded this frame's look yet. Include a plain
        // companion only at the edges of an offset display layout.
        bool guardAccents=cardPanels!=null&&cardPanels.Staggered||
            model.Preview.HasValue&&Cat.CardShapeKey(id,model.Preview.Value)!=0;
        model.CardAccentRoom=test||!guardAccents?RectangleF.Empty:new RectangleF(
            (float)((room.Left-area.Left-x)/unit),(float)((room.Top-area.Top-y)/unit),
            room.Width/unit,room.Height/unit);
#endif
        model.DrawDirect(dibPixels, side, bmpGraphics, drawX, drawY, unit, id, posture, time);
        return new Point(ox,oy);
    }
}
