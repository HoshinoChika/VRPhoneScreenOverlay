// Derived from ns-zzj/dsh-hos-scrcpy at c2f94df, see LICENSE.dsh-hos-scrcpy.
import com.huawei.hosscrcpy.api.*;
import java.io.*;
import java.nio.ByteBuffer;
import java.util.concurrent.atomic.AtomicBoolean;

public final class HarmonyBridge {
    private static final int MAX_PACKET = 16 * 1024 * 1024;
    private final DataOutputStream output;
    private final HosRemoteDevice device;
    private final AtomicBoolean running = new AtomicBoolean(true);

    HarmonyBridge(DataOutputStream output, HosRemoteDevice device) {
        this.output = output;
        this.device = device;
    }

    private synchronized void writeVideo(int active, ByteBuffer frame) {
        if (!running.get() || active != generation) return;
        int size = frame.remaining();
        if (size == 0) return;
        if (size > MAX_PACKET) Runtime.getRuntime().halt(3);
        try {
            output.writeInt(size);
            while (frame.hasRemaining()) {
                int count = Math.min(frame.remaining(), videoChunk.length);
                frame.get(videoChunk, 0, count);
                output.write(videoChunk, 0, count);
            }
            output.flush();
        } catch (IOException error) {
            Runtime.getRuntime().halt(4);
        }
    }

    private final byte[] videoChunk = new byte[8192];
    private volatile int generation;

    void startVideo() {
        int active = ++generation;
        device.startCaptureScreen(new ScreenCapCallback() {
            public void onReady() { }
            public void onException(Throwable error) { if (running.get() && active == generation) Runtime.getRuntime().halt(5); }
            public void onData(ByteBuffer buffer) {
                writeVideo(active, buffer);
            }
        });
    }

    void run() throws Exception {
        if (!device.isOnline()) throw new IOException();
        startVideo();
        DataInputStream commands = new DataInputStream(new BufferedInputStream(System.in));
        int x = 0, y = 0;
        boolean held = false;
        try {
            while (true) {
                int command = commands.read();
                if (command < 0 || command == 0) return;
                if (command >= 1 && command <= 3) {
                    x = commands.readInt();
                    y = commands.readInt();
                    if (command == 1 && !held) { device.onTouchDown(x, y); held = true; }
                    else if (command == 2 && held) device.onTouchMove(x, y);
                    else if (command == 3 && held) { device.onTouchUp(x, y); held = false; }
                } else if (command == 4 || command == 5) {
                    String key = command == 4 ? "2" : "1";
                    device.executeShellCommand("uinput -K -d " + key + " -u " + key, 3);
                } else if (command == 7) {
                    if (held) { device.onTouchUp(x, y); held = false; }
                } else if (command == 6) {
                    if (held) { device.onTouchUp(x, y); held = false; }
                    ++generation;
                    device.stopCaptureScreen();
                    synchronized (this) { output.writeInt(0); output.flush(); }
                    startVideo();
                } else throw new IOException();
            }
        } finally {
            running.set(false);
            try { if (held) device.onTouchUp(x, y); }
            finally { device.stopCaptureScreen(); }
        }
    }

    public static void main(String[] args) {
        DataOutputStream protocol = new DataOutputStream(new BufferedOutputStream(new FileOutputStream(FileDescriptor.out)));
        PrintStream discard = new PrintStream(new OutputStream() { public void write(int b) { } });
        System.setOut(discard);
        System.setErr(discard);
        try {
            if (args.length == 1 && args[0].equals("--selftest")) {
                Class.forName("com.huawei.hosscrcpy.api.HosRemoteDevice", false, HarmonyBridge.class.getClassLoader());
                String hdc = System.getenv("VRPSO_HDC_PATH");
                if (hdc != null && !new File(hdc).isFile()) throw new IOException();
                protocol.writeInt(MAX_PACKET);
                protocol.flush();
                return;
            }
            HosRemoteConfig config = new HosRemoteConfig(args[0]);
            config.setHdcPath(System.getenv("VRPSO_HDC_PATH"));
            config.setIp("127.0.0.1");
            config.setScale(1);
            config.setFrameRate(Integer.parseInt(args[1]));
            config.setIFrameInterval(2000);
            new HarmonyBridge(protocol, new HosRemoteDevice(config)).run();
            System.exit(0);
        } catch (Throwable error) {
            System.exit(2);
        }
    }
}
