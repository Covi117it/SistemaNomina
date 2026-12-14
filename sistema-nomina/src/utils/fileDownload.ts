import axios from 'axios';

export const downloadAuthenticatedFile = async (
  url: string,
  fallbackFilename: string
): Promise<void> => {
  const response = await axios.get<Blob>(url, { responseType: 'blob' });

  let filename = fallbackFilename;
  const contentDisposition = response.headers['content-disposition'];
  if (typeof contentDisposition === 'string') {
    const utf8Match = contentDisposition.match(/filename\*=UTF-8''([^;\n]+)/i);
    const asciiMatch = contentDisposition.match(/filename="?([^";\n]+)"?/i);
    if (utf8Match?.[1]) {
      filename = decodeURIComponent(utf8Match[1]);
    } else if (asciiMatch?.[1]) {
      filename = asciiMatch[1];
    }
  }

  const objectUrl = URL.createObjectURL(response.data);
  try {
    const link = document.createElement('a');
    link.href = objectUrl;
    link.download = filename;
    document.body.appendChild(link);
    link.click();
    link.remove();
  } finally {
    URL.revokeObjectURL(objectUrl);
  }
};
