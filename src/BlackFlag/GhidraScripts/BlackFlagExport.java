// BlackFlag: after Ghidra's analysis, write every function (name, address, decompiled C, assembly) as JSON lines,
// flushed one by one so BlackFlag can show them while the rest is still being decompiled.
// Args: <out file> [max functions]
//@category BlackFlag
import ghidra.app.script.GhidraScript;
import ghidra.app.decompiler.*;
import ghidra.program.model.listing.*;
import java.io.*;
import java.nio.charset.StandardCharsets;

public class BlackFlagExport extends GhidraScript {
    @Override
    public void run() throws Exception {
        String[] args = getScriptArgs();
        String out = args[0];
        int max = args.length > 1 ? Integer.parseInt(args[1]) : 4000;
        DecompInterface di = new DecompInterface();
        di.openProgram(currentProgram);
        FunctionManager fm = currentProgram.getFunctionManager();
        Listing listing = currentProgram.getListing();
        try (Writer w = new OutputStreamWriter(new FileOutputStream(out), StandardCharsets.UTF_8)) {
            w.write("{\"type\":\"info\",\"total\":" + fm.getFunctionCount() + ",\"lang\":\"" + esc(currentProgram.getLanguageID().toString())
                    + "\",\"base\":\"" + currentProgram.getImageBase() + "\"}\n");
            w.flush();
            int n = 0;
            for (Function f : fm.getFunctions(true)) {
                if (monitor.isCancelled() || n >= max) break;
                String c = "";
                DecompileResults r = di.decompileFunction(f, 30, monitor);
                if (r != null && r.decompileCompleted() && r.getDecompiledFunction() != null) c = r.getDecompiledFunction().getC();
                StringBuilder asm = new StringBuilder();
                int k = 0;
                for (Instruction ins : listing.getInstructions(f.getBody(), true)) {
                    if (k++ >= 400) { asm.append("...\n"); break; }
                    asm.append(ins.getAddress()).append("  ").append(ins.toString()).append('\n');
                }
                w.write("{\"type\":\"fn\",\"name\":\"" + esc(f.getName()) + "\",\"entry\":\"" + f.getEntryPoint() + "\",\"size\":"
                        + f.getBody().getNumAddresses() + ",\"c\":\"" + esc(c) + "\",\"asm\":\"" + esc(asm.toString()) + "\"}\n");
                w.flush();
                n++;
            }
            w.write("{\"type\":\"done\",\"count\":" + n + "}\n");
        }
        di.dispose();
    }

    static String esc(String s) {
        StringBuilder b = new StringBuilder();
        for (int i = 0; i < s.length(); i++) {
            char ch = s.charAt(i);
            if (ch == '"') b.append("\\\"");
            else if (ch == '\\') b.append("\\\\");
            else if (ch == '\n') b.append("\\n");
            else if (ch == '\t') b.append("\\t");
            else if (ch == '\r') { }
            else if (ch < 0x20) b.append(String.format("\\u%04x", (int) ch));
            else b.append(ch);
        }
        return b.toString();
    }
}
