// Native AppKit/GTK deliver input and own windows and IME. This adapter
// keeps the shared CardRoom input, timers and hit testing on their UI thread.
// No WinForms or System.Drawing.Common assembly is loaded.
using System;
using System.Collections.Generic;
using System.Drawing;

namespace System.Windows.Forms
{
    internal enum MouseButtons { None,Left,Right,Middle }
    internal enum DialogResult { None,OK,Cancel }
    internal enum BorderStyle { None }
    internal enum HorizontalAlignment { Left,Center,Right }
    internal enum Cursors { Default,Hand,SizeWE,SizeAll,IBeam }
    [Flags]
    internal enum Keys
    {
        Back=8, Tab=9, Enter=13, Escape=27, Space=32, PageUp=33, PageDown=34,
        End=35,Home=36,Left=37,Up=38,Right=39,Down=40,D0=48,D1=49,D3=51,D5=53,
        F=70,S=83,Z=90,NumPad1=97,NumPad5=101,Divide=111,F2=113,OemQuestion=191,
        KeyCode=65535,Shift=65536,Control=131072,Alt=262144
    }
    internal struct Message { internal nint LParam; }
    internal static class Application {internal static string ProductVersion=>typeof(Application).Assembly.GetName().Version.ToString(3);}
    internal static class SystemInformation {internal const int MouseWheelScrollDelta=120;}
    internal sealed class PaintEventArgs(Graphics g):EventArgs { internal Graphics Graphics=>g; }
    internal sealed class KeyEventArgs(Keys keys):EventArgs
    {
        internal Keys KeyCode=>keys&Keys.KeyCode;
        internal Keys KeyData=>keys;
        internal bool SuppressKeyPress;
        internal bool Handled {get;set;}
        internal bool Shift => (keys&Keys.Shift)!=0;
    }
    internal class MouseEventArgs(MouseButtons btn,int clicks,int x,int y,int delta):EventArgs
    {
        internal MouseButtons Button=>btn;
        internal int X=>x;
        internal int Y=>y;
        internal int Clicks=>clicks;
        internal int Delta=>delta;
        internal Point Location=>new(x,y);
    }
    internal sealed class HandledMouseEventArgs(MouseButtons btn,int x,int y,int delta)
        :MouseEventArgs(btn,0,x,y,delta)
    {
        internal bool Handled {get;set;}
    }
    internal sealed class Timer:IDisposable
    {
        internal bool Enabled { get;private set; }
        internal int Interval=16;
        internal event EventHandler Tick;
        internal void Start()=>Enabled=true;
        internal void Stop()=>Enabled=false;
        internal void Pump(){if(Enabled)Tick?.Invoke(this,EventArgs.Empty);}
        public void Dispose(){Stop();Tick=null;}
    }
    internal sealed class TextBox
    {
        internal event EventHandler TextChanged,LostFocus;
        internal event EventHandler<KeyEventArgs> KeyDown;
        internal BorderStyle BorderStyle{get;set;}
        internal int MaxLength{get;set;}=32767;
        internal bool ShortcutsEnabled{get;set;}
        internal HorizontalAlignment TextAlign{get;set;}
        internal Rectangle Bounds;
        internal string AccessibleName{get;set;}="";
        internal Font Font;
        internal Color BackColor,ForeColor;
        internal int PreferredHeight=>(int)Math.Ceiling((Font?.Size??14)*1.45);
        internal bool SelectRequested;
        internal bool Focused {get;private set;}
        bool visible;
        string text="";
        internal string Text{
            get=>text;
            set{
                var s=value??"";
                if(s.Length>MaxLength)s=s[..(MaxLength>0&&char.IsHighSurrogate(s[MaxLength-1])?MaxLength-1:MaxLength)];
                if(text==s)return;
                text=s;TextChanged?.Invoke(this,EventArgs.Empty);
            }
        }
        internal bool Visible{get=>visible;set{visible=value;if(!value){Focused=false;SelectRequested=false;}}}
        internal void Focus()=>Focused=true;
        internal void BringToFront()=>Focus();
        internal void Blur(){if(Focused){Focused=false;LostFocus?.Invoke(this,EventArgs.Empty);}}
        internal void SelectAll()=>SelectRequested=true;
        internal bool Key(Keys keys){
            var e=new KeyEventArgs(keys);
            KeyDown?.Invoke(this,e);
            return e.SuppressKeyPress||e.Handled;
        }
    }
    internal abstract class Form:IDisposable
    {
        internal string Text,AccessibleName;
        internal Color BackColor;
        internal bool Disposing{get;private set;}
        internal bool IsDisposed{get;private set;}
        internal bool Visible{get;private set;}
        internal bool Capture,Dirty=true;
        internal Cursors Cursor;
        internal Keys ModifierKeys;
        internal MouseButtons MouseButtons;
        internal double Opacity=1;
        internal Point Location;
        internal Size ClientSize;
        internal Rectangle Bounds{get=>new(Location,ClientSize);set{Location=value.Location;ClientSize=value.Size;}}
        internal int Width=>ClientSize.Width;
        internal int Height=>ClientSize.Height;
        internal DialogResult DialogResult;
        internal readonly List<TextBox> Controls=new();
        internal TextBox ActiveControl{
            get=>Controls.Find(b=>b.Visible&&b.Focused);
            set{foreach(var b in Controls)if(value!=b)b.Blur();else b.Focus();}
        }
        internal event EventHandler Shown;
        bool raised;
        internal bool Closed{get;private set;}
        internal void Show(){
            Visible=true;
            if(!raised){raised=true;Shown?.Invoke(this,EventArgs.Empty);}
            Invalidate();
        }
        internal void Hide(){Visible=false;Capture=false;}
        internal void Close(){Hide();Closed=true;}
        internal void Invalidate()=>Dirty=true;
        internal void Invalidate(Rectangle region)=>Invalidate();
        internal void Focus()=>ActiveControl=null;
        internal void Active(bool active){
            if(active)OnActivated(EventArgs.Empty);
            else {Capture=false;MouseButtons=MouseButtons.None;OnDeactivate(EventArgs.Empty);}
        }
        internal void Pointer(int type,int x,int y,int delta,int mods){
            ModifierKeys=(Keys)mods;
            if(type==2)MouseButtons=MouseButtons.Left;
            var e=type==5?new HandledMouseEventArgs(MouseButtons,x,y,delta):
                new MouseEventArgs(MouseButtons,type is 2 or 3 ?1:0,x,y,delta);
            switch(type){
                case 1:OnMouseMove(e);break;
                case 2:OnMouseDown(e);break;
                case 3:MouseButtons=MouseButtons.None;OnMouseUp(e);break;
                case 4:OnMouseLeave(EventArgs.Empty);break;
                case 5:OnMouseWheel(e);break;
                case 6:Capture=false;OnMouseCaptureChanged(EventArgs.Empty);MouseButtons=MouseButtons.None;break;
            }
        }
        internal bool Key(Keys keys,bool repeat=false){
            ModifierKeys=keys&~Keys.KeyCode;
            if(ActiveControl?.Key(keys)==true)return true;
            var m=new Message{LParam=repeat?1<<30:0};return ProcessCmdKey(ref m,keys);
        }
        internal void Draw(Graphics g){Dirty=false;OnPaint(new PaintEventArgs(g));}
        protected virtual void OnPaint(PaintEventArgs e){}
        protected virtual void OnActivated(EventArgs e){}
        protected virtual void OnDeactivate(EventArgs e){}
        protected virtual void OnMouseDown(MouseEventArgs e){}
        protected virtual void OnMouseMove(MouseEventArgs e){}
        protected virtual void OnMouseUp(MouseEventArgs e){}
        protected virtual void OnMouseWheel(MouseEventArgs e){}
        protected virtual void OnMouseLeave(EventArgs e){}
        protected virtual void OnMouseCaptureChanged(EventArgs e){}
        protected virtual bool ProcessCmdKey(ref Message m,Keys k)=>false;
        protected virtual void Dispose(bool disposing){IsDisposed=true;Controls.Clear();Shown=null;Hide();}
        public void Dispose(){if(!IsDisposed){Disposing=true;Dispose(true);Disposing=false;}}
    }
}
