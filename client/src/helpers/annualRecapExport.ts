export interface AnnualRecapImageRow {
  label: string;
  value: string;
}

export interface AnnualRecapImageColors {
  primary: string;
  secondary: string;
  textInverse: string;
}

export interface AnnualRecapImageFonts {
  body: string;
  display: string;
}

export interface AnnualRecapImageContent {
  year: number;
  title: string;
  subtitle: string;
  footer: string;
  colors: AnnualRecapImageColors;
  fonts: AnnualRecapImageFonts;
  rows: AnnualRecapImageRow[];
}

const escapeXml = (value: string): string =>
  value
    .replaceAll("&", "&amp;")
    .replaceAll("<", "&lt;")
    .replaceAll(">", "&gt;")
    .replaceAll('"', "&quot;")
    .replaceAll("'", "&apos;");

const getMetricValueFontSize = (value: string): number => {
  const characterCount = [...value].length;
  return Math.min(31, Math.max(16, 880 / Math.max(characterCount * 0.68, 1)));
};

export const buildAnnualRecapBackgroundSvg = (
  content: AnnualRecapImageContent,
): string => {
  const primary = escapeXml(content.colors.primary);
  const secondary = escapeXml(content.colors.secondary);
  const textInverse = escapeXml(content.colors.textInverse);
  const rows = content.rows
    .slice(0, 12)
    .map((_, index) => {
      const top = 380 + index * 118;
      return `
          <g transform="translate(72 ${top})">
            <rect width="936" height="96" rx="18" fill="${textInverse}" fill-opacity="0.09" />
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
    ${rows}
  </svg>`;
};

type AnnualRecapCanvasContext = Pick<
  CanvasRenderingContext2D,
  "fillStyle" | "font" | "globalAlpha" | "textBaseline" | "fillText"
>;

export const drawAnnualRecapImageText = (
  context: AnnualRecapCanvasContext,
  content: AnnualRecapImageContent,
): void => {
  const drawText = (
    text: string,
    x: number,
    y: number,
    font: string,
    fontSize: number,
    fontWeight: number,
    opacity: number,
    maxWidth: number,
  ) => {
    context.fillStyle = content.colors.textInverse;
    context.globalAlpha = opacity;
    context.font = `${fontWeight} ${fontSize}px ${font}`;
    context.textBaseline = "alphabetic";
    context.fillText(text, x, y, maxWidth);
  };

  drawText("BUDGET BOARD", 72, 100, content.fonts.body, 22, 400, 0.76, 936);
  drawText(content.title, 72, 190, content.fonts.display, 58, 700, 1, 936);
  drawText(content.subtitle, 72, 242, content.fonts.body, 26, 400, 0.82, 936);
  drawText(
    String(content.year),
    72,
    302,
    content.fonts.display,
    38,
    700,
    1,
    936,
  );

  content.rows.slice(0, 12).forEach((row, index) => {
    const top = 380 + index * 118;
    drawText(row.label, 100, top + 38, content.fonts.body, 21, 400, 0.76, 880);
    drawText(
      row.value,
      100,
      top + 76,
      content.fonts.display,
      getMetricValueFontSize(row.value),
      700,
      1,
      880,
    );
  });

  drawText(
    content.footer,
    72,
    432 + Math.max(content.rows.length, 1) * 118 + 110 - 38,
    content.fonts.body,
    18,
    400,
    0.76,
    936,
  );
};

export const downloadAnnualRecapImage = async (
  content: AnnualRecapImageContent,
): Promise<void> => {
  await Promise.all([
    document.fonts.load(`400 21px ${content.fonts.body}`),
    document.fonts.load(`700 58px ${content.fonts.display}`),
  ]);
  const image = new Image();
  const svgUrl = URL.createObjectURL(
    new Blob([buildAnnualRecapBackgroundSvg(content)], {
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
    drawAnnualRecapImageText(context, content);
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
