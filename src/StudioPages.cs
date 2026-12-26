using System;
using System.Drawing;
using System.Drawing.Drawing2D;
using Pocket;

sealed partial class StudioWindow
{
    void Gallery(Graphics g)
    {
        string[] names=words.Families;
        string[] suffix={"   12","   23","   15 + 1",""};
        for(int i=0;i<4;i++)
        {
            var tab=R(Rx+i*139,138,132,33);
            if(!current.ArtReady && i!=0){Write(g,names[i],tab,13,muted);continue;}
            bool selected=i==family;
            if(IsHover("family",i) || selected)
                FillRound(g,tab,10,selected?peach:panel,Color.Transparent,0);
            Write(g,names[i]+suffix[i],tab,13,selected?accentInk:muted,selected);
            AddZone(tab,"family",i);
        }
        if(Selection.Duo)PairPage(g);
        else if(family==2)
        {
            var team=R(Rx,184,Rw,65);
            bool selected=Selection.Group, hover=IsHover("role",40);
            FillRound(g,team,13,selected||hover?peach:soft,selected||hover?accent:line,selected?1.6f:1);
            Shelf.Paint(g,40,Rx+107,220,54);
            Write(g,words.AllFive,R(Rx+213,188,274,27),14,selected?accentInk:ink,true,true);
            Write(g,words.GroupTip,R(Rx+213,214,295,25),11.5f,muted,false,true);
            if(selected) Check(g,team.Right-21,team.Top+21);
            AddZone(team,"role",40);
            Grid(g,5,15,0,259,96,8);
        }
        else
        {
            Write(g,family==0?Loc.CoatSection:words.Title,R(Rx,181,241,32),14,ink,true,true);
            if(family==0)Btn(g,R(Rx+405,182,144,28),Loc.RandomCoat,"random",0,false,12);
            else
            {
                Btn(g,R(Rx+421,181,32,29),"‹","page",0,page==0,17);
                Write(g,(page+1)+"  /  2",R(Rx+454,182,60,27),12.5f,muted,true);
                Btn(g,R(Rx+517,181,32,29),"›","page",1,page==1,17);
            }
            Grid(g,4,family==1 && page==1?11:12,page*12,222,108,9);
        }
        Divider(g,Rx,579,Rx+Rw);
        Write(g,words.Label,R(Rx,589,54,38),13,muted,true,true);
        Bar(g,R(Rx+48,589,226,38),Loc.Sizes,Selection.Size,"size",12.5f);
        if(Selection.Figure)
        {
            Write(g,words.Place,R(Rx+310,589,73,38),13,muted,true,true);
            string text=Selection.Spot==4?"F2   "+Selection.Pin.X+", "+Selection.Pin.Y:words.Scenes[Selection.Spot+1];
            var box=R(Rx+385,590,164,36);
            Btn(g,box,text+"    ▾","place",0,places||Selection.Fixed,12.5f);
            if(places)PositionMenu(g);
        }
        else if(family==0)Write(g,words.CatCursor,R(Rx+284,589,265,38),11.5f,muted);
        else Write(g,words.StageOnly,R(Rx+284,589,265,38),12,muted);
    }
    void Grid(Graphics g,int columns,int total,int first,float top,float height,int gap)
    {
        float width=(Rw-(columns-1)*gap)/columns;
        for(int i=0;i<total;i++)
        {
            Partner card=Selection;
            card.Id=family==0?i:Shelf.IdAt(family==2,first+i);
            bool selected=Selection.Id==card.Id,hover=IsHover("role",card.Id);
            var tile=R(Rx+(i%columns)*(width+gap),top+(i/columns)*(height+gap),width,height);
            FillRound(g,tile,13,selected||hover?peach:soft,selected||hover?accent:line,selected?1.75f:1);
            float cx=tile.X+width*.5f;
            if(family==0)
                Portrait(g,card.Id,R(cx-40,tile.Y+1,80,80));
            else
            {
                float size=family==1?78:68;
                Shelf.Paint(g,card.Id,cx,tile.Y+size*.5+3,size);
            }
            Write(g,words.Name(card),R(tile.X+4,tile.Bottom-30,width-8,23),columns==4?12.5f:12,selected?accentInk:ink,selected);
            if(selected)Check(g,tile.Right-15,tile.Y+15);
            AddZone(tile,"role",card.Id);
        }
    }
    void PairPage(Graphics g)
    {
        var box=R(Rx,190,Rw,120);
        FillRound(g,box,17,peach,accent,1.35f);
        Portrait(g,6,R(Rx+20,206,86,86));
        Shelf.Paint(g,0,Rx+141,253,90);
        Write(g,words.PairTitle,R(Rx+206,206,320,36),18,ink,true,true);
        Write(g,words.PairInfo,R(Rx+206,244,318,25),13.5f,accentInk,true,true);
        Write(g,words.PairClose,R(Rx+206,269,320,24),12,muted,false,true);
        Check(g,box.Right-19,box.Top+20);
        Write(g,words.Mouse,R(Rx,325,340,29),14,ink,true,true);
        for(int i=0;i<4;i++)GestureCard(g,i,words.DuetNotes[i],i==2?3:i==3?2:i,364,62);
        Btn(g,R(Rx,514,269,46),words.Moves[8],"move",8,true,14);
        Btn(g,R(Rx+279,514,270,46),words.Moves[9],"move",9,false,14);
    }
    void PositionMenu(Graphics g)
    {
        var shadow=R(Rx+183,373,367,210);
        FillRound(g,shadow,17,Color.FromArgb(30,0,0,0),Color.Transparent,0);
        var panel=R(Rx+182,369,367,210);
        FillRound(g,panel,17,paper,line,1);
        AddZone(panel,"none",0);
        Write(g,words.Place,R(panel.X+18,379,300,25),13,ink,true,true);
        string[] labels=words.Scenes;
        for(int n=0;n<5;n++)
        {
            int m=n==0?0:n-1;
            RectangleF tile=n==0?R(panel.Left+16,410,335,31):
                R(panel.Left+16+(m%2)*171,447+(m/2)*37,164,31);
            Btn(g,tile,labels[n],"spot",n-1,Selection.Spot==n-1,12);
        }
        Write(g,words.PositionTip,R(panel.X+14,520,339,24),11.5f,muted);
        Write(g,labels[5]+"    F2",R(panel.X+14,543,339,24),12.5f,accentInk,true);
    }
    void Flag(Graphics g,float y,string label,string tag,bool on)
    {
        RectangleF row=R(Rx,y,Rw,46);
        bool hover=IsHover(tag,0);
        FillRound(g,row,11,hover?peach:soft,hover?accent:line,1);
        Write(g,label,R(Rx+14,y,Rw-80,46),13,ink,true,true);
        float x=Rx+Rw-57;
        FillRound(g,R(x,y+12,42,22),11,on?accent:C(dark?0x596270:0xc3c7ce),Color.Transparent,0);
        Dot(g,x+(on?31:11),y+23,8,Color.White);
        AddZone(row,tag,0);
    }
    void Toys(Graphics g)
    {
        Write(g,Loc.CursorSection,R(Rx,142,Rw,34),15,ink,true,true);
        Write(g,words.CatCursor,R(Rx,173,Rw,24),12.5f,muted,false,true);
        for(int i=0;i<8;i++)
        {
            var box=R(Rx+(i%2)*280,207+(i/2)*57,269,48);
            bool import=i==7, selected=current.CursorToy==i;
            string tag=import?"cursorImport":"cursor";
            int index=import?0:i;
            bool hover=IsHover(tag,index);
            FillRound(g,box,12,selected||hover?peach:import?panel:soft,selected||hover?accent:line,selected?1.6f:1);
            var icon=R(box.X+12,box.Y+9,30,30);
            if(!import)CursorToys.DrawToyIcon(g,icon,i,dark,customThumb);
            else Write(g,"+",icon,21,accentInk,true);
            string title=import?Loc.CursorImport:Loc.Cursors[i];
            if(i==CursorToys.Custom && !String.IsNullOrEmpty(current.CustomCursorPath))
                title=System.IO.Path.GetFileNameWithoutExtension(current.CustomCursorPath);
            Write(g,title,R(box.X+53,box.Y,box.Width-82,48),13,selected?accentInk:ink,true,true);
            if(selected)Check(g,box.Right-19,box.Y+24);
            AddZone(box,tag,index);
        }
        Flag(g,441,Loc.LaserTrailLabel,"laserTrail",current.LaserTrail);
        Flag(g,497,Loc.ToyReactionLabel,"toyReaction",current.ToyReaction);
        Flag(g,553,Loc.YarnLabel,"yarn",current.Yarn);
        Write(g,Loc.CursorSafeNote,R(Rx,604,Rw,26),12,muted,false,true);
    }
    void GestureCard(Graphics g,int i,string title,int key,float top,float height)
    {
        var box=R(Rx+(i%2)*280,top+(i/2)*(height+9),269,height);
        string tag=family==0?"cat":"move";
        bool hover=IsHover(tag,key);
        FillRound(g,box,12,hover?peach:soft,hover?accent:line,1);
        RectangleF pill=R(box.X+11,box.Y+height*.5f-13,74,26);
        FillRound(g,pill,8,panel,Color.Transparent,0);
        Write(g,words.Keys[i],pill,11.5f,muted,true);
        Write(g,title,R(box.X+89,box.Y,175,height),13,hover?accentInk:ink,true);
        AddZone(box,tag,key);
    }
    void Actions(Graphics g)
    {
        Write(g,words.Mouse+"    ·    "+words.Name(Selection),R(Rx,140,Rw,36),15,ink,true,true);
        for(int i=0;i<4;i++)
        {
            int key=family==0?4+i:i==2?(Selection.Group?4:3):i==3?2:i;
            string title=family==0?Loc.StudioActions[key]:family==3?words.DuetNotes[i]:words.Moves[key];
            GestureCard(g,i,title,key,184,60);
        }
        Write(g,words.Gestures,R(Rx,327,Rw,32),14,ink,true,true);
        if(family==0)
        {
            int[] moves={0,1,2,3,8,9,10,11,12};
            for(int i=0;i<moves.Length;i++)
            {
                int key=moves[i];
                Btn(g,R(Rx+(i%3)*186,365+(i/3)*66,176,56),key==12?Loc.QuickChips[2]:Loc.StudioActions[key],"cat",key,false,13);
            }
        }
        else
        {
            int[] list=family==3?new[]{8,9,6,7,5,10}:Selection.Id==0?new[]{6,7,5,10}:new[]{5,10};
            for(int i=0;i<list.Length;i++)
            {
                int key=list[i];
                var box=R(Rx+(i%2)*280,366+(i/2)*63,269,54);
                if(key==6 || key==7)
                {
                    bool hover=IsHover("move",key);
                    FillRound(g,box,12,hover?peach:soft,hover?accent:line,1);
                    Shelf.PaintExpression(g,key-4,box.X+50,box.Y+27);
                    Write(g,words.Moves[key],R(box.X+76,box.Y,170,54),13,ink,true);
                    AddZone(box,"move",key);
                }
                else Btn(g,box,key==10?words.Normal:words.Moves[key],"move",key,false,13);
            }
            if(list.Length<=2)
            {
                if(Selection.Group)Shelf.Paint(g,40,Rx+274,490,90);
                else Shelf.Paint(g,Selection.Id,Rx+274,489,109);
                Write(g,Selection.Group?words.GroupTip:words.Help,R(Rx,542,Rw,26),12.5f,muted);
            }
        }
        Divider(g,Rx,582,Rx+Rw);
        Write(g,words.StageOnly,R(Rx,593,Rw,31),12.5f,muted,false,true);
    }
    void Options(Graphics g)
    {
        Write(g,words.Audio+"   ·   "+words.Families[family],R(Rx,144,Rw-185,34),15,ink,true,true);
        Btn(g,R(Rx+379,145,170,33),Book.Muted?words.SoundOn:words.MuteAll,"mute",0,Book.Muted,12.5f);
        Bar(g,R(Rx,193,Rw,46),new[]{Loc.Mute,"15%","35%","65%","100%"},Book.Levels[family],"vol",13);
        Write(g,words.SoundTip,R(Rx,246,Rw,30),12.5f,muted,false,true);
        Flag(g,289,words.Privacy,"captureHide",current.HideFromCapture);
        if(current.HideFromCapture && !current.PrivacyReady)Write(g,words.HideError,R(Rx,336,Rw,26),12,warning,false,true);
        Write(g,Loc.LanguageSection,R(Rx,369,Rw,29),14,ink,true,true);
        Bar(g,R(Rx,408,Rw,43),Locale.NativeNames,current.Lang,"lang",12.5f);
        Write(g,words.HotkeyHint,R(Rx,469,Rw,34),12.5f,muted,false,true);
        Divider(g,Rx,523,Rx+Rw);
        Write(g,"PawCursor   2.0.0",R(Rx,554,273,43),12.5f,muted,true,true);
        var exit=R(Rx+315,554,234,43);
        FillRound(g,exit,11,IsHover("quit",0)?peach:soft,line,1);
        Write(g,Loc.Quit,exit,13,warning,true);
        AddZone(exit,"quit",0);
    }
}
