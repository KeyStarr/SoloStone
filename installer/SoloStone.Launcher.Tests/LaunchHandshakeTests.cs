using System;
using SoloStone;

static partial class Program
{
    // #197: the launch marker's wait, on a virtual clock. The plain deadline extends while the client
    // stays alive and its log advances (a slow first boot: BepInEx extraction, an antivirus scan), and
    // while the plugin's own check holds; both extensions are bounded. The stop message routes on the
    // timed-out flag and the exit code read BEFORE any kill, so a killed client's meaningless code
    // cannot relabel a timeout as another failure.
    sealed class VirtualClock
    {
        internal DateTime At=new DateTime(2026,12,4,0,0,0,DateTimeKind.Utc);
        internal int Polls;
        internal DateTime Now() => At;
        internal void Sleep(int milliseconds) { Polls++; At=At.AddMilliseconds(milliseconds); }
    }
    static void LaunchHandshakeTests() {
        // The marker appears inside the plain deadline.
        var clock=new VirtualClock();
        bool timedOut=true;
        int markerAt=10; // polls, not seconds: the poll closure counts its calls
        int polls=0;
        Check(LaunchWait.Wait(()=>polls++==markerAt?LaunchWait.Poll.Ready:LaunchWait.Poll.Waiting,null,null,30,330,600,clock.Now,clock.Sleep,out timedOut) && !timedOut,
            "the marker inside the deadline confirms the launch");
        // Nothing advances: the wait ends at the deadline and reports a timeout.
        clock=new VirtualClock();
        Check(!LaunchWait.Wait(()=>LaunchWait.Poll.Waiting,null,null,5,330,600,clock.Now,clock.Sleep,out timedOut) && timedOut && clock.At.Second==5,
            "a client that never confirms times out at the plain deadline");
        // #197: past the deadline, a client whose log keeps advancing keeps the wait alive.
        clock=new VirtualClock();
        polls=0;
        Check(LaunchWait.Wait(()=>polls++==44?LaunchWait.Poll.Ready:LaunchWait.Poll.Waiting,null,()=>true,5,330,600,clock.Now,clock.Sleep,out timedOut) && !timedOut,
            "a slow first boot that is still logging is not killed at the deadline");
        // The progress extension has its own bound.
        clock=new VirtualClock();
        Check(!LaunchWait.Wait(()=>LaunchWait.Poll.Waiting,null,()=>true,5,330,7,clock.Now,clock.Sleep,out timedOut) && timedOut && clock.At.Second==7,
            "the progress extension stops at its own bound");
        // Progress that stalls at the deadline stops the wait there.
        clock=new VirtualClock();
        polls=0;
        Check(!LaunchWait.Wait(()=>{ polls++; return LaunchWait.Poll.Waiting; },null,()=>polls<=26,5,330,600,clock.Now,clock.Sleep,out timedOut) && timedOut && clock.At.Second==5,
            "a client whose log stopped advancing still times out at the deadline");
        // The plugin's own check hold extends the wait as before.
        clock=new VirtualClock();
        Check(!LaunchWait.Wait(()=>LaunchWait.Poll.Waiting,()=>true,null,5,9,600,clock.Now,clock.Sleep,out timedOut) && timedOut && clock.At.Second==9,
            "the check hold extends the wait only to its own bound");
        // A client that exits or writes an unusable marker stops without a timeout.
        clock=new VirtualClock();
        Check(!LaunchWait.Wait(()=>LaunchWait.Poll.Exited,null,()=>true,30,330,600,clock.Now,clock.Sleep,out timedOut) && !timedOut && clock.Polls==0,
            "a client that exits stops the wait at once, however the log advances");
        clock=new VirtualClock();
        Check(!LaunchWait.Wait(()=>LaunchWait.Poll.Bad,null,null,30,330,600,clock.Now,clock.Sleep,out timedOut) && !timedOut && clock.Polls==0,
            "an oversized marker file stops the wait at once");
        // The stop message: timeout vs pre-kill exit code.
        Check(LaunchStop.Message(true,null,code=>"exit "+code)==LaunchStop.TimeoutMessage,"a timeout prints the timeout message");
        Check(LaunchStop.Message(true,-1,code=>"exit "+code)==LaunchStop.TimeoutMessage,"the killed client's meaningless code cannot relabel the timeout (#197)");
        Check(LaunchStop.Message(false,0,code=>"exit "+code)==LaunchStop.NoConfirmMessage,"a clean exit without the marker prints the plugin message");
        Check(LaunchStop.Message(false,null,code=>"exit "+code)==LaunchStop.NoConfirmMessage,"a stopped client without a code prints the plugin message");
        Check(LaunchStop.Message(false,42,code=>"exit "+code)=="exit 42","a real exit code keeps its own message");
        Check(LaunchStop.TimeoutMessage.Contains("did not confirm the mod in time") && LaunchStop.NoConfirmMessage.Contains("offline safety plugin"),
            "both stop messages stay the player's words");
    }
}
