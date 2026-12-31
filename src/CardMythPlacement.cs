#if PAW_CARD_LAB
using System;
using System.Drawing;

internal sealed partial class Cat
{
    // Only the new silhouettes, fitted garments and gesture props can
    // reach past the ordinary follower envelope. Leave plain coats alone.
    internal static int CardShapeKey(int id,PetLook outfit){
        if(outfit.Myth!=0)return 200+outfit.Myth;
        if(outfit.Buddy!=0)return outfit.Buddy;
        if(outfit.CardHead!=0||outfit.CardNeck!=0||outfit.CardTrick!=0)return 300+id;
        // The four original hats and collars have no card-specific number.
        // Distinguish a card overlay from a manual wardrobe selection.
        if(outfit.Hat==HatType.None&&outfit.Collar==CollarType.None)return 0;
        return CardCloset.Live!=null&&CardCloset.Overlay(id,Outfits.Saved[id])?300+id:0;
    }
    internal int CardModelKey {get{return CardShapeKey(cardId,look);}}
    internal RectangleF CardAccentRoom;
    internal V CardSmartTip;

    // Clear jump height for each fitted hat on a cat at the steepest
    // camera pitch. The entries follow the persisted CardWear order.
    static readonly byte[] hatJump={
        52,40,40,43,39,45,41,42,28,40,38,45,40,39,45,34,45,44,
        41,38,37,43,38,36,38,39,38,40,34,36,33,43,31,45,34};

    void CardJump(){
        int h=look.CardHead;
        double peak=h<hatJump.Length?hatJump[h]:28;
        // Stock headwear uses different anchors and size rules, especially
        // on long necks. Only trim the combinations whose tops reach the rim.
        bool knit=h==0&&look.Hat==HatType.Knit;
        if(myth!=0){
            if(h!=0)peak-=4;
            if(knit&&myth==CardMyths.Baize)peak=44;
            switch(myth){
                case CardMyths.Moon:case CardMyths.Fox:peak=Math.Min(peak,40);break;
                case CardMyths.Griffin:peak=Math.Min(peak,36);break;
                case CardMyths.FrostDeer:peak=Math.Min(peak,32);break;
                case CardMyths.Ember:peak=Math.Min(peak,30);break;
                case CardMyths.LionDance:peak=Math.Min(peak,knit?40:44);break;
            }
        }else if(home!=0){
            if(h!=0){
                if(home==CardHome.Camel)peak-=18;
                else if(home==CardHome.Donkey)peak-=9;
                else if(home==CardHome.SnowLeopard||home==CardHome.Pony||home==CardHome.Bear)peak-=7;
                else peak-=4;
            }else if(home==CardHome.Lynx||home==CardHome.Sphynx||home==CardHome.Serval)peak=40;
            else if(knit){
                if(home==CardHome.Camel)peak=24;
                else if(home==CardHome.SnowLeopard)peak=36;
                else if(home==CardHome.Bengal)peak=39;
                else if(home==CardHome.Fold||home==CardHome.Persian)peak=42;
            }else if(look.Hat==HatType.Beret&&(home==CardHome.Bengal||home==CardHome.SnowLeopard))peak=46;
        }else if(tide!=0){
            if(h!=0)peak-=tide==CardTide.Longneck?21:2;
            else if(tide==CardTide.Longneck&&look.Hat!=HatType.None)
                peak=knit?18:look.Hat==HatType.Beret?26:28;
        }else if(coat==Cameo)peak=Math.Min(peak,40);
        else if(h==0){
            if(animal==null)peak=knit?42:coat<RedPanda?45:52;
            else if(animal.Kind=="fox")peak=knit?42:48;
            else if(animal.Kind=="rabbit"||(knit&&animal.Kind=="lop"))peak=48;
        }
        if(peak>=52)return;
        // Match the original slope at takeoff and touchdown. Compress
        // only the additional height, leaving the horizontal pursuit,
        // contact, arc duration and low-amplitude motion alone.
        double lift=p.offset.y;
        if(peak>=36){
            // Keep the initial arc exactly, then ease into the last part
            // of the jump. Slope remains positive, even at full height.
            double trim=52-peak,u=Math.Max(0,1-(52-lift)/(3*trim));
            p.offset.y=lift-trim*u*u;
            return;
        }
        double reach=Math.Min(12,.48*peak);
        double toe=reach*Math.Tanh(lift/reach);
        p.offset.y=toe+(lift-toe)*((peak-reach)/(52-reach));
    }

    // Estimate the entering prop on the facing side only. Use the solved
    // anchors so short snouts and long beaks make different amounts of room.
    internal double EntrySpace(int trick,double facing){
        if(trick==CardGestures.Ripple)
            return Math.Min(60,55.83+facing*V.Mix(chest,hips,.41).x)+23;
        if(trick==CardGestures.Parasol)return 86;
        if(trick==CardGestures.Accordion)return Math.Min(82,44+facing*(pawCenters[0].x+pawCenters[1].x)*.5);
        return Math.Min(88,56+facing*head.x);
    }

    bool EmptyStrip(int start,int step,int n){
        for(int k=0;k<n;k++,start+=step)if(parts[start]!=0)return false;
        return true;
    }

    // Span already tracks a conservative box for the current pose. Only
    // inspect strips of that box which could actually cross the work area.
    // The mask excludes the soft shadow and drifting, translucent particles.
    internal Rectangle MythLimits(double x,double y,float unit,Size area){
        int l=xMin,r=xMax,t=yMin,b=yMax;
        double k=unit/samples;
        int rim=BodyOutline?radius:0;
        x-=X0*unit;y-=Y0*unit;
        while(l<r && x+k*(l+cropLeft-rim)<1 && EmptyStrip(t*w+l,w,b-t+1))l++;
        while(r>l && x+k*(r+cropLeft+rim+1)>area.Width-1 && EmptyStrip(t*w+r,w,b-t+1))r--;
        while(t<b && y+k*(t+cropTop-rim)<1 && EmptyStrip(t*w+l,1,r-l+1))t++;
        while(b>t && y+k*(b+cropTop+rim+1)>area.Height-1 && EmptyStrip(b*w+l,1,r-l+1))b--;
        l+=cropLeft;r+=cropLeft;t+=cropTop;b+=cropTop;
        return Rectangle.FromLTRB((int)Math.Floor(x+k*(l-rim))-1,(int)Math.Floor(y+k*(t-rim))-1,
            (int)Math.Ceiling(x+k*(r+rim+1))+1,(int)Math.Ceiling(y+k*(b+rim+1))+1);
    }
}

#if !PAW_PORTABLE
partial class DesktopCat
{
    int previousModel,previousCardSpot;
    double cubX,cubY;
    Point lastCubPointer;
    Rectangle lastCardRoom;
    static double ReleaseCorner(double offset,int low,int high,double slack,double change){
        double excess=offset-Ease.Bound(0,low,high);
        return offset+(Ease.Bound(excess,-slack,slack)-excess)*change;
    }
    void PlaceMyth(Input input,float unit,ref Point origin){
        int key=PanelActor(model.CardModelKey);
        if(test||key==0){
            previousModel=0;return;
        }
        bool classic=DesktopRole.Spot==Partner.Classic;
        bool fresh=input.reset||previousModel!=key||previousCardSpot!=DesktopRole.Spot||guide.Alpha==0;
        // The tap step starts at the already displayed foot. Reapplying
        // the previous display shift would count the same offset twice.
        if(fresh||kitten.SteppingToTap)cubX=cubY=0;
        if(fresh)lastCardRoom=Rectangle.Empty;
        previousModel=key;previousCardSpot=DesktopRole.Spot;
        if(key<0&&(!cardPanels.Staggered||Math.Abs(cubX)<.5&&Math.Abs(cubY)<.5&&
            cardPanels.InsideBand(new Rectangle(origin.X,origin.Y,side,side)))){
            cubX=cubY=0;hasTip=false;lastCubPointer=input.pointer;lastCardRoom=Rectangle.Empty;
            return;
        }
        // Recover towards the usual gap gradually. A waving tail should not
        // kick the whole pet back and forth when the pointer stops by an edge.
        bool parked=!fresh&&lastCubPointer==input.pointer;
        double decay=parked?1:Math.Exp(-8*input.dt);
        if(!parked&&cardPanels!=null&&cardPanels.HasBend&&cubX!=0&&cubY!=0){
            // At an inside corner both offsets can be a full body length.
            // A tiny mouse nudge should not release both in a single kick.
            double travel=Math.Abs(input.pointer.X-lastCubPointer.X)+Math.Abs(input.pointer.Y-lastCubPointer.Y);
            double budget=300*unit*input.dt+.6*travel;
            decay=Math.Max(decay,1-budget/Math.Sqrt(cubX*cubX+cubY*cubY));
        }
        lastCubPointer=input.pointer;
        decay*=1-kitten.ContactWeight;
        cubX*=decay;cubY*=decay;
        Rectangle box=new Rectangle(origin.X,origin.Y,side,side);
        Rectangle room=new Rectangle(Point.Empty,area.Size);
        if(cardPanels!=null&&cardPanels.Staggered){
            Rectangle bounds=model.MythLimits(kitten.x,kitten.y,unit,area.Size);
            room=cardPanels.Fit(bounds,input.pointer,lastCardRoom);
        }
        lastCardRoom=room;
        if(!room.Contains(box)){
            box=model.MythLimits(kitten.x-room.Left,kitten.y-room.Top,unit,room.Size);
            box.Offset(room.Left,room.Top);
            if(kitten.CardSeconds>=0)PropMargins(origin,unit,room,ref box);
            if(parked&&cardPanels!=null&&cardPanels.HasBend&&kitten.ContactWeight==0){
                // An elbow can push on both axes in succession. Let go of a
                // stale offset here instead of waiting for the next mouse pixel.
                // Keep enough slack for breathing and tail movement.
                double change=Ease.Follow(5,input.dt);
                cubX=ReleaseCorner(cubX,room.Left-box.Left,room.Right-box.Right,8*unit,change);
                cubY=ReleaseCorner(cubY,room.Top-box.Top,room.Bottom-box.Bottom,8*unit,change);
            }
        }else if(parked&&kitten.CardSeconds<0){
            cubX*=Math.Exp(-8*input.dt);cubY*=Math.Exp(-8*input.dt);
        }
        cubX=Ease.Bound(cubX,room.Left-box.Left,room.Right-box.Right);
        cubY=Ease.Bound(cubY,room.Top-box.Top,room.Bottom-box.Bottom);
        int dx=(int)Math.Round(cubX),dy=(int)Math.Round(cubY);
        bool free=classic&&guide.KeepClear&&guide.Alpha==255&&!input.noPointer&&!input.grab&&!kitten.ball&&
            kitten.hit==0&&kitten.ContactWeight==0&&!kitten.SteppingToTap;
        if(free){
            bool sample=!fresh&&hasTip&&!parked;
            int x=input.pointer.X-area.X-origin.X,y=input.pointer.Y-area.Y-origin.Y;
            int vx=sample?x-lastTip.X:0,vy=sample?y-lastTip.Y:0;
            lastTip=new Point(x,y);
            int beforeX=dx,beforeY=dy;
            double tick=Ease.Bound(60*input.dt,.52,1.75);
            // A large jump or a slow frame makes extrapolation less
            // reliable. Ease back to testing the actual tip in that case.
            double slow=Ease.Ramp(tick,1,1.25);
            double trust=Ease.Ramp((Math.Abs(vx)+Math.Abs(vy))/unit,48-26*slow,30-21*slow);
            vx=(int)Math.Round(vx*trust);vy=(int)Math.Round(vy*trust);
            ClearMythTip(x-dx,y-dy,vx,vy,box,room,tick,unit,parked&&!hasTip,ref dx,ref dy);
            if(beforeX!=dx||beforeY!=dy){
                if(sample){
                    // At a quick reversal let the shift brake a step, but
                    // avoid adding a second kick to the follower's turn.
                    double ux=origin.X+beforeX-lastFoot.X,uy=origin.Y+beforeY-lastFoot.Y;
                    double ax=ux-lastStep.X,ay=uy-lastStep.Y;
                    int mx=dx-beforeX,my=dy-beforeY;
                    double keep=1;
                    if(ux*mx+uy*my>0)keep=Ease.Ramp(Math.Sqrt(ux*ux+uy*uy)/(unit*tick),17,10);
                    if(ax*mx+ay*my>0)keep=Math.Min(keep,Ease.Ramp(Math.Sqrt(ax*ax+ay*ay)/(unit*tick),11,4));
                    keep+=(1-keep)*slow;
                    dx=beforeX+(int)Math.Round(mx*keep);
                    dy=beforeY+(int)Math.Round(my*keep);
                }
                cubX=dx;cubY=dy;
            }
            lastStep=sample?new Point(origin.X+dx-lastFoot.X,origin.Y+dy-lastFoot.Y):Point.Empty;
            lastFoot=new Point(origin.X+dx,origin.Y+dy);
        }
        hasTip=free;
        if(dx==0&&dy==0)return;
        // The overlay, follow contact, silhouette exclusion and trail share
        // this translation. The native click indicator stays on the pointer.
        origin.Offset(dx,dy);kitten.x+=dx;kitten.y+=dy;
        guide.ShiftFootprint(dx,dy);
    }
    // Props live outside the 3D silhouette. Only visit off-screen rows or
    // columns beyond the model's own bounds while a trick is actually playing.
    unsafe bool CubLine(int a,int step){
        int* data=(int*)dibPixels;
        for(int j=0;j<side;j++,a+=step)if(((uint)data[a]>>24)>=144)return true;
        return false;
    }
    void PropMargins(Point origin,float unit,Rectangle room,ref Rectangle box){
        int l=box.Left,r=box.Right,t=box.Top,b=box.Bottom;
        int limitX=room.Right-origin.X,limitY=room.Bottom-origin.Y;
        int x0=Math.Min(side,Math.Min(room.Left-origin.X,l-origin.X)),x1=Math.Max(0,Math.Max(limitX,r-origin.X));
        int y0=Math.Min(side,Math.Min(room.Top-origin.Y,t-origin.Y)),y1=Math.Max(0,Math.Max(limitY,b-origin.Y));
        for(int j=0;j<x0;j++)if(CubLine(j,side)){l=origin.X+j;break;}
        for(int j=side-1;j>=x1;j--)if(CubLine(j,side)){r=origin.X+j+1;break;}
        for(int j=0;j<y0;j++)if(CubLine(side*j,1)){t=origin.Y+j;break;}
        for(int j=side-1;j>=y1;j--)if(CubLine(side*j,1)){b=origin.Y+j+1;break;}
        box=Rectangle.FromLTRB(l,t,r,b);
        if(kitten.CardEquipped==10||kitten.CardEquipped==17){
            // Reserve the entering star or flowerpot while still invisible.
            // This prevents a one-frame kick when either becomes opaque.
            bool star=kitten.CardEquipped==10;
            double rise=Ease.Ramp(kitten.CardSeconds,0,star?.24:.43);
            double sideSign=Math.Sin(kitten.pose.yaw)<-.34?-1:1;
            double x=kitten.x+unit*sideSign*(star?-67:63.54);
            double y=kitten.y-unit*101;
            int d=(int)Math.Ceiling(15*unit);
            if(x<room.Left+d)cubX=Math.Max(cubX,(room.Left+d-x)*rise);
            if(x>room.Right-d)cubX=Math.Min(cubX,(room.Right-d-x)*rise);
            if(star)cubY=Math.Max(cubY,Math.Max(0,room.Top+d-y)*rise);
        }
        // A translucent prop becomes solid a few frames after it appears.
        // Make room over that interval, never in a single corrective step.
        int action=kitten.CardEquipped;
        if(action>=CardGestures.Firefly&&action<=CardGestures.Parasol&&action!=CardGestures.Cups){
            double delay=action==CardGestures.Ripple?.35:action==CardGestures.Conch?.31:
                action==CardGestures.Accordion?.64:action==CardGestures.Parasol?1.32:.265;
            double rise=Ease.Ramp(kitten.CardSeconds,0,delay);
            double facing=Math.Sin(kitten.pose.yaw)<-.34?-1:1;
            double margin=unit*model.EntrySpace(action,facing);
            if(facing<0&&kitten.x<room.Left+margin)cubX=Math.Max(cubX,(room.Left+margin-kitten.x)*rise);
            if(facing>0&&kitten.x>room.Right-margin)cubX=Math.Min(cubX,(room.Right-margin-kitten.x)*rise);
            if(action==CardGestures.Parasol&&kitten.y<room.Top+124*unit)cubY=Math.Max(cubY,(room.Top+124*unit-kitten.y)*rise);
        }
    }
    unsafe bool CubInk(int x,int y){
        return (uint)x<(uint)side&&(uint)y<(uint)side&&((uint)((int*)dibPixels)[y*side+x]>>24)>=128;
    }
    Point lastTip,lastFoot,lastStep;
    bool hasTip;
    static readonly Point[] tipRays={
        new Point(0,-1),new Point(0,1),new Point(-1,0),new Point(1,0),
        new Point(-1,-1),new Point(-1,1),new Point(1,-1),new Point(1,1)};

    // Probe two spots along the short path of the pointer relative to
    // the rendered pet. In open space this costs just three pixel reads.
    void ClearMythTip(int x,int y,int vx,int vy,Rectangle box,Rectangle room,double tick,float unit,bool released,ref int dx,ref int dy){
        bool blocked=CubInk(x,y);
        if(!blocked&&vx==0&&vy==0)return;
        double horizon=Math.Min(2.25/tick,3.75);
        int aheadX=(int)Math.Round(vx*horizon),aheadY=(int)Math.Round(vy*horizon);
        if(!blocked&&!CubInk(x+aheadX,y+aheadY)&&!CubInk(x+aheadX/2,y+aheadY/2))return;
        // Prefer a short sidestep that also clears the next sample.
        // Check each candidate against the real, potentially joined screens.
        int margin=(int)Math.Ceiling(dpi),reach=(int)Math.Ceiling(36*unit);
        double speed=Math.Max(1,Math.Sqrt(vx*vx+vy*vy)),best=double.MaxValue;
        int mx=0,my=0;
        foreach(Point ray in tipRays){
            // A forecast alone must not reverse a sidestep in progress.
            // Small rounding offsets and an actual hit are free to turn.
            if(!blocked&&ray.X*dx+ray.Y*dy < -3*unit)continue;
            double len=ray.X==0||ray.Y==0?1:1.414;
            double dot=Math.Max(0,(ray.X*vx+ray.Y*vy)/(len*speed));
            for(int step=1;step<=reach;step++){
                int a=step*ray.X,b=step*ray.Y;
                if(box.Left+dx+a<room.Left||box.Top+dy+b<room.Top||box.Right+dx+a>room.Right||box.Bottom+dy+b>room.Bottom)break;
                double cost=step*len*(1+dot*1.4);
                if(cost>=best)break;
                int u=x-a,v=y-b;
                if(CubInk(u,v)||CubInk(u-margin,v)||CubInk(u+margin,v)||CubInk(u,v-margin)||CubInk(u,v+margin))continue;
                bool future=CubInk(u+aheadX,v+aheadY)||CubInk(u+aheadX/2,v+aheadY/2);
                if(future&&!blocked)continue;
                if(future)cost+=15*unit;
                if(cost<best){best=cost;mx=a;my=b;}
                if(!future)break;
            }
        }
        if(mx==0&&my==0)return;
        // A hotspot can cut clear through a turning wing. Keep a bounded
        // velocity even if the nearest free spot is on the other side.
        double budget=released?12:tick*(blocked?6.8:5.3);
        double limit=Math.Min(1,Math.Ceiling(unit*budget)/Math.Sqrt(mx*mx+my*my));
        dx+=(int)Math.Round(mx*limit);dy+=(int)Math.Round(my*limit);
    }
}
#endif
#endif
