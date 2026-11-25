import { spawn } from "node:child_process";
import net from "node:net";

function waitForPort(port) {
  return new Promise((resolve) => {
    const attempt = () => {
      const socket = net.connect(port, "127.0.0.1", () => {
        socket.end();
        resolve();
      });
      socket.on("error", () => setTimeout(attempt, 200));
    };
    attempt();
  });
}

const vite = spawn("npx", ["vite", "--host", "127.0.0.1", "--port", "4782", "--strictPort"], { stdio: "inherit", shell: true });
await waitForPort(4782);
await new Promise((resolve, reject) => {
  const compile = spawn("npx", ["tsc", "-p", "tsconfig.electron.json"], { stdio: "inherit", shell: true });
  compile.on("exit", (code) => (code === 0 ? resolve() : reject(new Error("Electron compile failed"))));
});
await import("./copy-preload.mjs");
const electron = spawn("npx", ["electron", "."], { stdio: "inherit", shell: true, env: { ...process.env, VITE_DEV_SERVER_URL: "http://127.0.0.1:4782" } });
const stop = () => {
  vite.kill();
  electron.kill();
};
process.on("SIGINT", stop);
electron.on("exit", () => {
  vite.kill();
  process.exit(0);
});
