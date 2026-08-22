import { describe, expect, it } from "vitest";
import { constantTimeEqual, generateToken, hashToken } from "../src/security";

describe("token security", () => {
  it("generates URL-safe random tokens", () => {
    const first = generateToken();
    const second = generateToken();
    expect(first).toMatch(/^[A-Za-z0-9_-]{43}$/);
    expect(first).not.toBe(second);
  });

  it("hashes deterministically", async () => {
    expect(await hashToken("secret")).toBe(await hashToken("secret"));
    expect(await hashToken("secret")).not.toBe(await hashToken("different"));
  });

  it("compares registration keys", () => {
    expect(constantTimeEqual("same-value", "same-value")).toBe(true);
    expect(constantTimeEqual("same-value", "other-value")).toBe(false);
  });
});

