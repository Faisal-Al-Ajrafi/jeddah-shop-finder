import { test, expect, type Page } from "@playwright/test";

// The API is mocked so the smoke test runs without Oracle. The map itself may not
// draw without an API key; the test only checks the panel workflow.
const square = (x: number, y: number, d = 0.004) => ({
  type: "Polygon",
  coordinates: [[[x, y], [x + d, y], [x + d, y + d], [x, y + d], [x, y]]],
});

async function mockApi(page: Page) {
  await page.route("**/api/categories", (r) =>
    r.fulfill({ json: [{ key: "pharmacy", labelEn: "Pharmacy", labelAr: "صيدلية" }] }));

  await page.route("**/api/districts", (r) =>
    r.fulfill({
      json: {
        type: "FeatureCollection",
        features: [{ type: "Feature", id: 1, properties: { id: 1, nameAr: "الروضة", nameEn: "Al Rawdah" }, geometry: square(39.15, 21.56, 0.03) }],
      },
    }));

  await page.route("**/api/score**", (r) => {
    const hexes = Array.from({ length: 8 }, (_, i) => ({
      h3: `88${i}`, rank: i + 1, score: 0.6 - i * 0.05, scoreAbs: 0.9 - i * 0.05, scoreN: 1 - i / 7,
      demandN: 0.9 - i * 0.1, competitionN: i / 10, accessN: 0.8,
      population: 9000 - i * 800, competitors: i, anchorWeight: 5,
      anchors: { mall: i === 0 ? 1 : 0, school: 1, mosque: 2 },
      roadMeters: 100 + i * 50, roadName: "Prince Sultan Rd", lon: 39.155 + i * 0.004, lat: 21.565,
    }));
    return r.fulfill({
      json: {
        district: 1, category: "pharmacy", weights: { demand: 0.45, competition: 0.35, access: 0.2 },
        hexes: { type: "FeatureCollection", features: hexes.map((p) => ({ type: "Feature", id: p.h3, properties: p, geometry: square(p.lon, p.lat) })) },
        top5: hexes.slice(0, 5),
      },
    });
  });
}

test("pick a category and district, get 5 spots", async ({ page }) => {
  await mockApi(page);
  await page.goto("/");

  await page.getByTestId("category-select").click();
  await page.getByRole("option", { name: /صيدلية/ }).click();

  await page.getByLabel(/الحي/).click();
  await page.getByRole("option", { name: /الروضة/ }).click();

  await expect(page.getByTestId("top5-item")).toHaveCount(5);

  await page.getByTestId("top5-item").first().click();
  await expect(page.getByText(/لماذا الموقع رقم 1/)).toBeVisible();
  await expect(page.getByText(/المنافسون ضمن 500 م/)).toBeVisible();
});
