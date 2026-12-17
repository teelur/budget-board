export interface AnnualRecapImageRow {
  label: string;
  value: string;
}

export interface AnnualRecapImageColors {
  primary: string;
  secondary: string;
  textInverse: string;
}

export interface AnnualRecapImageContent {
  year: number;
  title: string;
  subtitle: string;
  footer: string;
  colors: AnnualRecapImageColors;
  rows: AnnualRecapImageRow[];
}

const escapeXml = (value: string): string =>
  value
    .replaceAll("&", "&amp;")
    .replaceAll("<", "&lt;")
    .replaceAll(">", "&gt;")
    .replaceAll('"', "&quot;")
    .replaceAll("'", "&apos;");

export const buildAnnualRecapSvg = (
  content: AnnualRecapImageContent,
): string => {
  const primary = escapeXml(content.colors.primary);
  const secondary = escapeXml(content.colors.secondary);
  const textInverse = escapeXml(content.colors.textInverse);
  const rows = content.rows
    .slice(0, 12)
    .map((row, index) => {
      const top = 380 + index * 118;
      return `
          <g transform="translate(72 ${top})">
            <rect width="936" height="96" rx="18" fill="${textInverse}" fill-opacity="0.09" />
            <text x="28" y="38" fill="${textInverse}" fill-opacity="0.76" font-family="Arial, sans-serif" font-size="21">${escapeXml(row.label)}</text>
            <text x="28" y="76" fill="${textInverse}" font-family="Arial, sans-serif" font-size="31" font-weight="700" textLength="880" lengthAdjust="spacingAndGlyphs">${escapeXml(row.value)}</text>
          </g>`;
    })
    .join("");
  const height = 432 + Math.max(content.rows.length, 1) * 118 + 110;

  return `<svg xmlns="http://www.w3.org/2000/svg" width="1080" height="${height}" viewBox="0 0 1080 ${height}">
    <defs>
      <linearGradient id="background" x1="0" y1="0" x2="1" y2="1">
        <stop offset="0%" stop-color="${primary}" />
        <stop offset="100%" stop-color="${secondary}" />
      </linearGradient>
    </defs>
    <rect width="1080" height="${height}" rx="40" fill="url(#background)" />
    <text x="72" y="100" fill="${textInverse}" fill-opacity="0.76" font-family="Arial, sans-serif" font-size="22" letter-spacing="3">BUDGET BOARD</text>
    <text x="72" y="190" fill="${textInverse}" font-family="Arial, sans-serif" font-size="58" font-weight="700">${escapeXml(content.title)}</text>
    <text x="72" y="242" fill="${textInverse}" fill-opacity="0.82" font-family="Arial, sans-serif" font-size="26">${escapeXml(content.subtitle)}</text>
    <text x="72" y="302" fill="${textInverse}" font-family="Arial, sans-serif" font-size="38" font-weight="700">${content.year}</text>
    ${rows}
    <text x="72" y="${height - 38}" fill="${textInverse}" fill-opacity="0.76" font-family="Arial, sans-serif" font-size="18">${escapeXml(content.footer)}</text>
  </svg>`;
};

export const downloadAnnualRecapImage = async (
  content: AnnualRecapImageContent,
): Promise<void> => {
  const image = new Image();
  const svgUrl = URL.createObjectURL(
    new Blob([buildAnnualRecapSvg(content)], {
      type: "image/svg+xml;charset=utf-8",
    }),
  );

  try {
    await new Promise<void>((resolve, reject) => {
      image.onload = () => resolve();
      image.onerror = () =>
        reject(new Error("The recap image could not be rendered."));
      image.src = svgUrl;
    });

    const canvas = document.createElement("canvas");
    canvas.width = 1080;
    canvas.height = image.naturalHeight;
    const context = canvas.getContext("2d");
    if (context === null) {
      throw new Error("The recap image canvas is unavailable.");
    }

    context.drawImage(image, 0, 0);
    const png = await new Promise<Blob>((resolve, reject) => {
      canvas.toBlob((blob) => {
        if (blob === null) {
          reject(new Error("The recap image could not be saved."));
          return;
        }

        resolve(blob);
      }, "image/png");
    });
    const pngUrl = URL.createObjectURL(png);
    const link = document.createElement("a");

    try {
      link.href = pngUrl;
      link.download = `budget-board-year-in-review-${content.year}.png`;
      document.body.appendChild(link);
      link.click();
      link.remove();
    } finally {
      window.setTimeout(() => URL.revokeObjectURL(pngUrl), 1000);
    }
  } finally {
    URL.revokeObjectURL(svgUrl);
  }
};
