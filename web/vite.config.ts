import { defineConfig } from "vitest/config";
import react from "@vitejs/plugin-react";

// The dev server sends /api to the C# API (dotnet run --project src/CurveEngine.Api, port 5000).
export default defineConfig({
  plugins: [react()],
  server: { proxy: { "/api": "http://localhost:5000" } },
  test: { include: ["test/**/*.test.ts"] },
});
