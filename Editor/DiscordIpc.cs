using System;
using System.IO;
using System.IO.Pipes;
using System.Text;
using System.Threading;

namespace NowEditing
{
    /// <summary>
    /// Tells the Discord client what the user is doing (Rich Presence). Uses no SDK: it writes directly to the
    /// named pipe the Discord client keeps open (discord-ipc-0 to 9).
    ///
    /// Connecting and sending all happen on a worker thread. When Discord is not running, waiting for the pipe
    /// can take more than a second, and this keeps that from stalling the caller. The caller only hands over the
    /// text to show with <see cref="Set(string,string,long)"/>; when the connection drops, it reconnects by
    /// itself and sends the last text again.
    ///
    /// Does not depend on Unity (UnityEngine is not used).
    /// </summary>
    public sealed class DiscordIpc : IDisposable
    {
        private const int OpHandshake = 0;
        private const int OpFrame = 1;
        private const int OpClose = 2;
        private const int OpPing = 3;
        private const int RetrySeconds = 20;
        private const int ResponseTimeoutSeconds = 30; // how long to wait for Discord to answer before reconnecting
        private const int MinSendIntervalMs = 1500; // Discord ignores activity updates that come too often

        private readonly string clientId;
        private readonly int processId;
        private readonly int keepAliveSeconds;
        private readonly Action<string> log;
        private readonly object gate = new object();
        private readonly AutoResetEvent wake = new AutoResetEvent(false);
        private readonly Thread thread;

        private volatile bool running = true;
        private volatile bool connected;
        private NamedPipeClientStream pipe; // created by the worker thread; closed from outside only on dispose
        private string wantedDetails;       // text to show (first line). Both lines null clears the activity
        private string wantedState;         // second line. Optional
        private long wantedStart;           // when the elapsed time starts (Unix seconds). 0 shows no time
        private bool dirty;

        /// <summary>Whether it is connected to the Discord client (the value the worker thread last saw).</summary>
        public bool Connected { get { return connected; } }

        /// <param name="clientId">The Application ID from the Discord Developer Portal.</param>
        /// <param name="processId">ID of the process the activity belongs to. Discord clears the activity when that process exits.</param>
        /// <param name="log">Called on the worker thread. Pass something thread-safe (Debug.Log is).</param>
        /// <param name="keepAliveSeconds">
        /// When greater than 0, a PING is sent at this interval while there is nothing to send, to see whether
        /// the connection is still alive. A pipe does not show that it is broken until it is written to, so this
        /// is what lets it reconnect soon after Discord restarts while the activity stays unchanged for a long
        /// time. With 0, a broken connection is noticed only when the text next changes.
        /// </param>
        public DiscordIpc (string clientId, int processId, Action<string> log, int keepAliveSeconds = 0)
        {
            this.clientId = clientId;
            this.processId = processId;
            this.keepAliveSeconds = keepAliveSeconds;
            this.log = log ?? (_ => { });
            thread = new Thread(Loop) { IsBackground = true, Name = "DiscordIpc" };
            thread.Start();
        }

        /// <summary>Changes the text to show. Does nothing when the text is the same.</summary>
        public void Set (string details)
        {
            Set(details, null, 0);
        }

        /// <summary>
        /// Sends two lines and the elapsed time together. Does nothing when they are the same as before.
        /// Discord rejects lines shorter than 2 or longer than 128 characters (a rejection is logged).
        /// </summary>
        /// <param name="state">The second line. Null for none.</param>
        /// <param name="startUnixSeconds">When the elapsed time starts (Unix seconds). 0 shows no time.</param>
        public void Set (string details, string state, long startUnixSeconds)
        {
            lock (gate)
            {
                if (wantedDetails == details && wantedState == state && wantedStart == startUnixSeconds) return;
                wantedDetails = details;
                wantedState = state;
                wantedStart = startUnixSeconds;
                dirty = true;
            }
            wake.Set();
        }

        public void Dispose ()
        {
            if (!running) return;
            running = false;
            wake.Set();
            // Closing the connection makes Discord clear the activity. It also releases a thread blocked in a read.
            try { pipe?.Dispose(); } catch { }
            thread.Join(300);
        }

        private void Loop ()
        {
            var nextTry = DateTime.MinValue;
            var lastIo = DateTime.UtcNow;
            var warned = false;
            while (running)
            {
                var sent = false;
                try
                {
                    if (pipe == null || !pipe.IsConnected)
                    {
                        ClosePipe();
                        if (DateTime.UtcNow >= nextTry)
                        {
                            var ok = Connect();
                            // Counted from the end of the attempt: one that timed out is not retried at once.
                            nextTry = DateTime.UtcNow.AddSeconds(RetrySeconds);
                            if (ok)
                            {
                                warned = false;
                                connected = true;
                                lastIo = DateTime.UtcNow;
                                lock (gate) dirty = HasActivity();
                            }
                            else if (!warned && running)
                            {
                                warned = true;
                                log("[Discord] Could not connect to the Discord client (is it running?). Retrying every " + RetrySeconds + " seconds.");
                            }
                        }
                    }

                    if (pipe != null && pipe.IsConnected)
                    {
                        string details, state;
                        long start;
                        bool send;
                        lock (gate)
                        {
                            send = dirty;
                            details = wantedDetails;
                            state = wantedState;
                            start = wantedStart;
                            dirty = false;
                        }
                        if (send)
                        {
                            Write(OpFrame, ActivityPayload(details, state, start));
                            string answer;
                            if (ReadFrame(out answer) == OpClose) throw new IOException("Discord closed the connection");
                            sent = true;
                            lastIo = DateTime.UtcNow;
                            var shown = details == null && state == null ? "(cleared)" : details + (state != null ? " / " + state : "");
                            if (answer.Contains("\"evt\":\"ERROR\"")) log("[Discord] Discord rejected the activity (" + shown + "): " + answer);
                            else log("[Discord] " + shown);
                        }
                        else if (keepAliveSeconds > 0 && (DateTime.UtcNow - lastIo).TotalSeconds >= keepAliveSeconds)
                        {
                            // If Discord has quit, this throws and the loop goes on to reconnect below.
                            Write(OpPing, "{}");
                            string answer;
                            if (ReadFrame(out answer) == OpClose) throw new IOException("Discord closed the connection");
                            lastIo = DateTime.UtcNow;
                        }
                    }
                }
                catch (Exception e)
                {
                    if (running) log("[Discord] Connection lost: " + e.GetType().Name + ": " + e.Message);
                    ClosePipe();
                    lock (gate) dirty = HasActivity();
                }

                if (!running) break;
                // After a send, rest a little before the next one (of the changes in between, only the last goes out).
                if (sent) Thread.Sleep(MinSendIntervalMs);
                bool pending;
                lock (gate) pending = dirty && pipe != null;
                // With nothing to send, wait for new text. Wake up now and then to check the connection.
                if (!pending && running) wake.WaitOne(pipe != null ? 3000 : 5000);
            }
            ClosePipe();
        }

        private bool Connect ()
        {
            for (var i = 0; i < 10 && running; i++)
            {
                NamedPipeClientStream candidate = null;
                try
                {
                    // Asynchronous, so that a read can be given a time limit and closing the pipe releases a
                    // read that is still waiting.
                    candidate = new NamedPipeClientStream(".", "discord-ipc-" + i, PipeDirection.InOut, PipeOptions.Asynchronous);
                    candidate.Connect(120);
                }
                catch (Exception)
                {
                    // Nothing is listening on this pipe number, or it cannot be opened. Try the next one.
                    candidate?.Dispose();
                    continue;
                }

                pipe = candidate;
                if (!running) break; // disposed while connecting; the caller closes the pipe
                try
                {
                    Write(OpHandshake, "{\"v\":1,\"client_id\":\"" + Escape(clientId) + "\"}");
                    string answer;
                    if (ReadFrame(out answer) == OpClose)
                    {
                        // The same Application ID would be refused on the other pipe numbers too.
                        ClosePipe();
                        log("[Discord] Discord refused the connection (check the Application ID)");
                        return false;
                    }
                    log("[Discord] Connected (discord-ipc-" + i + ")");
                    return true;
                }
                catch (Exception e)
                {
                    // Something is listening but did not complete the handshake. Try the next number.
                    ClosePipe();
                    if (running) log("[Discord] discord-ipc-" + i + ": " + e.Message);
                }
            }
            ClosePipe();
            return false;
        }

        // Call with gate held.
        private bool HasActivity ()
        {
            return wantedDetails != null || wantedState != null;
        }

        private string ActivityPayload (string details, string state, long startUnixSeconds)
        {
            string activity;
            if (details == null && state == null) activity = "null";
            else
            {
                var sb = new StringBuilder("{");
                if (details != null) sb.Append("\"details\":\"").Append(Escape(details)).Append("\",");
                if (state != null) sb.Append("\"state\":\"").Append(Escape(state)).Append("\",");
                // Discord takes the start time in milliseconds.
                if (startUnixSeconds > 0) sb.Append("\"timestamps\":{\"start\":").Append(startUnixSeconds * 1000).Append("},");
                sb.Length -= 1;
                activity = sb.Append('}').ToString();
            }
            return "{\"cmd\":\"SET_ACTIVITY\",\"args\":{\"pid\":" + processId + ",\"activity\":" + activity +
                   "},\"nonce\":\"" + Guid.NewGuid().ToString("N") + "\"}";
        }

        private void Write (int opcode, string json)
        {
            var body = Encoding.UTF8.GetBytes(json);
            var frame = new byte[8 + body.Length];
            BitConverter.GetBytes(opcode).CopyTo(frame, 0);
            BitConverter.GetBytes(body.Length).CopyTo(frame, 4);
            body.CopyTo(frame, 8);
            pipe.Write(frame, 0, frame.Length);
        }

        /// <summary>Reads one frame and returns its opcode. The payload goes into <paramref name="body"/>.</summary>
        private int ReadFrame (out string body)
        {
            var head = ReadExact(8);
            var opcode = BitConverter.ToInt32(head, 0);
            var length = BitConverter.ToInt32(head, 4);
            if (length < 0 || length > 1 << 20) throw new IOException("Unexpected frame length: " + length);
            body = length > 0 ? Encoding.UTF8.GetString(ReadExact(length)) : "";
            return opcode;
        }

        private byte[] ReadExact (int count)
        {
            var buffer = new byte[count];
            var read = 0;
            while (read < count)
            {
                var pending = pipe.ReadAsync(buffer, read, count - read);
                // On a timeout the caller closes the pipe, which completes the abandoned read.
                if (!((IAsyncResult)pending).AsyncWaitHandle.WaitOne(ResponseTimeoutSeconds * 1000))
                    throw new TimeoutException("Discord did not respond within " + ResponseTimeoutSeconds + " seconds");
                var n = pending.GetAwaiter().GetResult();
                if (n <= 0) throw new EndOfStreamException("Discord closed the connection");
                read += n;
            }
            return buffer;
        }

        private void ClosePipe ()
        {
            connected = false;
            try { pipe?.Dispose(); } catch { }
            pipe = null;
        }

        private static string Escape (string value)
        {
            var sb = new StringBuilder(value.Length + 8);
            foreach (var c in value)
            {
                if (c == '\\') sb.Append("\\\\");
                else if (c == '"') sb.Append("\\\"");
                else if (c < ' ') sb.Append(' ');
                else sb.Append(c);
            }
            return sb.ToString();
        }
    }
}
