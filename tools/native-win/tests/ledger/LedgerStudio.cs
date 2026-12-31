#if PAW_NATIVE_LEDGER_CHECKS && PAW_NATIVE_STUDIO_CHECKS
using System;
using System.Diagnostics;
using System.IO;
using System.Threading;

// This driver is linked only into LedgerStudioChecks.exe. Use the real
// editor, gallery and album, but a deterministic clock and no audio output.
partial class DesktopCat
{
    void NativeLedgerCheck(){
        var state=NativeState;
        state.Refresh();
        NativeRequire(NativeOffline&&state.Ready&&NativeMenuFixture()&&studio.Visible&&
            studio.Opacity==0&&studio.Lounge!=null,"not an isolated Studio session");
        // The offline path never asks for network time. Apply the mock
        // parent's stamp through the same validation as a connected host.
        var date=NativeHostState.TrustedDate(state.Day,state.DayMs,state.Stamp,GetTickCount64());
        NativeRequire(date.HasValue,"fixture date unavailable");
        var page=studio.Lounge;
        var pace=companionPacks;
        page.SetHostSound(false,true);
        page.Refresh();
        pace.Stop();
        int step=state.Count;
        int added=pace.Pulse(date,0,800,true);
        NativeRequire(pace.Ready&&pace.HasToday&&pace.Day==date.Value.Date&&
            added==(step==5?1:step==8?2:0),"unexpected initial credit at step "+step);
        if(added>0)page.PackRefresh(true,true);
        switch(step){
            case 1:
                NativeRequire(pace.Elapsed==1199000&&pace.Today==1&&pace.Rotation.Mode==2&&
                    pace.OfferPending,"first desktop award missing");
                page.LedgerStash(1);
                NativeRequire(pace.Pulse(date,1000,800,true)==1&&pace.Elapsed==1200000&&
                    pace.Issued==2&&pace.OfferPending,"Studio failed to cross 20 minutes");
                break;
            case 2:
                NativeRequire(pace.Elapsed==3599000&&pace.Today==2&&pace.OfferPending,
                    "host did not preserve the second award");
                page.LedgerOpen(2,2);
                break;
            case 3:
                NativeRequire(pace.Elapsed==3600000&&pace.Today==3&&pace.OfferPending,
                    "third award or pending album lost");
                page.LedgerOpen(2,3);
                page.LedgerOpen(2,5);
                page.LedgerOpen(1,5);
                // Less than the normal checkpoint interval. Only the normal
                // Studio shutdown flush can carry this progress to Rust.
                NativeRequire(pace.Pulse(date,15000,800,true)==0&&pace.Elapsed==3615000,
                    "short final interval lost");
                break;
            case 4:
            case 5:
                NativeRequire(pace.Issued==step&&pace.Today==(step==4?4:1)&&
                    pace.Rotation.Due&&pace.Rotation.Mode==(step==4?2:1),"rotation state mismatch");
                NativeRequire(pace.Rotation.TrySwitch(pace,CardCloset.Live,roster.Current,artReady,RotateStudioFit)
                    &&!pace.Rotation.Due,"rotation not consumed");
                if(step==4){
                    page.LedgerOpen(1,5);
                    pace.Rotation.Configure(CompanionRotation.Daily,false);
                    NativeRequire(pace.Phase==PackPhase.Full,"daily cap not reached");
                }else{
                    NativeRequire(pace.OfferPending&&page.SwitchPackNotices()&&!pace.Prompts&&
                        page.SwitchPackNotices()&&pace.Prompts&&!pace.OfferPending,"notification replayed");
                }
                break;
            case 6:
            case 7:
                NativeRequire(pace.Issued==(step==6?5:6)&&pace.OfferPending==(step==7),
                    "new day or album-only balance incorrect");
                page.LedgerOpen(1,5);
                break;
            case 8:
            case 9:
                NativeRequire(pace.Issued==9&&pace.Today==4&&pace.Phase==PackPhase.Full,
                    "legacy adjustment applied twice");
                page.LedgerStash(4);
                break;
            case 10:
            case 11:
                NativeRequire(pace.Issued==(step==10?6:4)&&pace.Today==(step==10?1:4)&&
                    pace.OfferPending,"backup was not recovered");
                page.LedgerStash(step==10?1:4);
                // A normal user preference change writes the recovered row
                // back to the primary without spending or issuing a packet.
                NativeRequire(page.SwitchPackNotices()&&page.SwitchPackNotices()&&
                    pace.Prompts&&!pace.OfferPending,"recovery duplicated a notification");
                break;
            default:throw new InvalidDataException("Unknown ledger step");
        }
        NativeRequire(pace.Ready,"journal unavailable");
        NativeMark("ledger"+step);
    }
}

internal sealed partial class CardRoom
{
    static void RequireLedger(bool ok,string message){
        if(!ok)throw new InvalidOperationException(message);
    }
    internal void LedgerStash(int balance){
        ReceiveDesktopPack();
        RequireLedger(modal==1&&book.Banked==balance,"no packet to store");
        Stash();
        RequireLedger(!book.Schedule.OfferPending&&book.Banked==balance&&
            session.Prefs.Held>=0&&!book.Pending,"storing spent a packet");
    }
    internal void LedgerOpen(int balance,int flips){
        // Rotation reapplies the newly selected companion's sound level.
        SetHostSound(false,true);
        RequireLedger(liveWindow&&DailyMode&&book.Banked==balance&&HostSilent,"invalid opening state");
        bool resume=book.Pending;
        if(resume)RequireLedger(flips==3&&book.Mask==5&&book.Seen==2,"pending cards were rerolled");
        if(flips==2)RequireLedger(session.Prefs.Held>=0,"lost stored packet");
        int count=book.Cards.Count;
        ReceiveDesktopPack();
        if(!resume)Reveal();
        int left=balance-(resume?0:1);
        RequireLedger(modal==2&&book.Banked==left&&book.Pending&&
            book.Cards.Count==count+(resume?0:5)&&!book.Tear(0),"incorrect debit or overlapping packets");
        for(int i=0;i<flips;i++){
            now+=1;
            int index=flips==2?2*i:NextBack();
            int seen=book.Seen;
            PickBack(index);
            var wait=Stopwatch.StartNew();
            while(turning>=0&&wait.ElapsedMilliseconds<4000){
                now+=.7;
                AdvanceFan();
                if(turning>=0)Thread.Sleep(1);
            }
            RequireLedger(turning<0&&book.Seen==seen+1&&book.Banked==left,"flip did not commit");
        }
        if(flips==2)RequireLedger(book.Mask==5,"wrong pending card mask");
        else{
            RequireLedger(!book.Pending&&session.Prefs.Held<0,"final flip did not file");
            DismissFan();
            if(left==0)RequireLedger(!book.CanTear&&!book.Tear(0),"extra packet granted");
        }
    }
}
#endif
