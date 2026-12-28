export function readResult(
  status: number | null,
  output: string,
  version: string,
): { result: 'published' | 'exists' | 'failed'; message: string };
