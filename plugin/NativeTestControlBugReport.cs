#if !SOLOSTONE_RELEASE
using System;
using MiniJSON;

// Test control for the one-click bug report form (#463). bugreport-open opens the form, bugreport-set writes the three
// fields ("doing"/"expected"/"actual"), bugreport-submit runs the player's submit (the clipboard gets the composed
// report; a non-zero lane logs the deeplink without opening Discord, BugReportFormLogic's dry run), bugreport-close
// closes it. state.bugReport reports the fields, the clipboard text and the confirmation.
internal sealed partial class NativeTestControl
{
    private void HandleBugReport(ControlEnvelope envelope)
    {
        AssertMainThread();
        var request = envelope.Request;
        var operation = ledger.Accept(request, out bool added);
        if (!added) { OperationReply(envelope.Connection, request, operation); return; }
        if (fault != null) Reject(operation, "Mutations frozen: " + fault);
        else if ((DateTime.UtcNow - request.ReceivedUtc).TotalSeconds > 10) Reject(operation, "Expired before execution");
        else if (!Enabled(out string enabledToken) || token != enabledToken)
        { Reject(operation, "Control flag changed"); Stop("Control flag changed"); }
        else
        {
            try
            {
                switch (request.Command)
                {
                    case "bugreport-open": NativeBugReportFormUI.Open(); operation.Detail["open"] = true; break;
                    case "bugreport-set":
                        if (request.Has("doing")) operation.Detail["doing"] = SetField(request.Text("doing", 2000), 0);
                        if (request.Has("expected")) operation.Detail["expected"] = SetField(request.Text("expected", 2000), 1);
                        if (request.Has("actual")) operation.Detail["actual"] = SetField(request.Text("actual", 2000), 2);
                        break;
                    case "bugreport-submit":
                        NativeBugReportFormUI.SubmitForTest();
                        operation.Detail["submitted"] = true;
                        break;
                    case "bugreport-close": NativeBugReportFormUI.Close(); operation.Detail["open"] = false; break;
                }
                operation.Phase = "settled";
            }
            catch (Exception error) { Reject(operation, error.GetBaseException().Message); }
        }
        OperationReply(envelope.Connection, request, operation);
    }

    private static string SetField(string value, int index)
    {
        NativeBugReportFormUI.SetAnswerForTest(index, value);
        return value;
    }
}
#endif
