const supportedTypes: Record<string, string> = {
  ".jpg": "image/jpeg",
  ".jpeg": "image/jpeg",
  ".png": "image/png",
  ".pdf": "application/pdf"
};

export function validateFileName(fileName: string): { safeName: string; extension: string; contentType: string } {
  const name = fileName.trim();
  if (!name || name === "." || name === ".." || name.includes("/") || name.includes("\\") || name.includes("\0"))
    throw new Error("Invalid file name.");
  const dot = name.lastIndexOf(".");
  const extension = dot >= 0 ? name.slice(dot).toLowerCase() : "";
  const contentType = supportedTypes[extension];
  if (!contentType) throw new Error("Unsupported file type.");
  return { safeName: name, extension, contentType };
}

export function signatureMatches(bytes: Uint8Array, contentType: string): boolean {
  if (contentType === "image/jpeg") return bytes.length >= 3 && bytes[0] === 0xff && bytes[1] === 0xd8 && bytes[2] === 0xff;
  if (contentType === "image/png") {
    const png = [0x89, 0x50, 0x4e, 0x47, 0x0d, 0x0a, 0x1a, 0x0a];
    return bytes.length >= png.length && png.every((value, index) => bytes[index] === value);
  }
  if (contentType === "application/pdf") {
    const pdf = [0x25, 0x50, 0x44, 0x46, 0x2d];
    return bytes.length >= pdf.length && pdf.every((value, index) => bytes[index] === value);
  }
  return false;
}

export function contentDisposition(fileName: string): string {
  const fallback = fileName.replace(/[^a-zA-Z0-9._-]/g, "_").slice(0, 120) || "download";
  return `attachment; filename="${fallback}"; filename*=UTF-8''${encodeURIComponent(fileName)}`;
}

