import { describe, expect, it } from "vitest";
import { contentDisposition, signatureMatches, validateFileName } from "../src/files";

describe("file security", () => {
  it("accepts supported names", () => {
    expect(validateFileName("document.pdf").contentType).toBe("application/pdf");
    expect(validateFileName("photo.JPEG").contentType).toBe("image/jpeg");
  });

  it("rejects paths and unsupported extensions", () => {
    expect(() => validateFileName("../secret.pdf")).toThrow();
    expect(() => validateFileName("folder\\secret.pdf")).toThrow();
    expect(() => validateFileName("program.exe")).toThrow();
  });

  it("checks magic bytes", () => {
    expect(signatureMatches(new Uint8Array([0x25, 0x50, 0x44, 0x46, 0x2d]), "application/pdf")).toBe(true);
    expect(signatureMatches(new Uint8Array([1, 2, 3, 4, 5]), "application/pdf")).toBe(false);
  });

  it("creates a safe download header", () => {
    const header = contentDisposition("مستند.pdf");
    expect(header).toContain("filename*=UTF-8''");
    expect(header).not.toContain("\r");
  });
});

