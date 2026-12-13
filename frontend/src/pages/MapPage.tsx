import { useEffect, useMemo, useRef, useState } from "react";
import { useQuery } from "@tanstack/react-query";
import {
  Alert, Autocomplete, Box, Button, Chip, CircularProgress, Divider, FormControl, InputLabel,
  LinearProgress, List, ListItemButton, ListItemText, MenuItem, Paper, Select, Slider, Stack, TextField, Typography,
  Accordion, AccordionSummary, AccordionDetails,
} from "@mui/material";
import ExpandMoreIcon from "@mui/icons-material/ExpandMore";
import PrintIcon from "@mui/icons-material/Print";
import ArcMap from "@arcgis/core/Map";
import MapView from "@arcgis/core/views/MapView";
import Basemap from "@arcgis/core/Basemap";
import BasemapStyle from "@arcgis/core/support/BasemapStyle";
import GraphicsLayer from "@arcgis/core/layers/GraphicsLayer";
import SimpleFillSymbol from "@arcgis/core/symbols/SimpleFillSymbol";
import type Graphic from "@arcgis/core/Graphic";
import { getCategories, getDistricts, getScore } from "../api/client";
import { DEFAULT_WEIGHTS, type DistrictFeature, type HexProps, type ScoreResponse, type Weights } from "../api/types";
import { geoJsonFeatures, graphicFromGeoJsonFeature } from "../arcgis/sdk";
import { SCORE_CLASSES, colorFor, createHexLayer, renderHexes, restyle } from "../map/hexLayer";

const JEDDAH_CENTER: [number, number] = [39.19, 21.54];

const ANCHOR_LABELS: Record<string, string> = {
  mall: "مولات", hospital: "مستشفيات", university: "جامعات", school: "مدارس",
  clinic: "عيادات", mosque: "مساجد", office: "مكاتب",
};

const errorText = (e: unknown) =>
  (e as { response?: { data?: { error?: string } } })?.response?.data?.error ?? (e as Error)?.message ?? String(e);

const num = (n: number) => n.toLocaleString("en-US");
const competitorsText = (n: number) => (n === 0 ? "لا منافسين" : n === 1 ? "منافس واحد" : n === 2 ? "منافسان" : `${n} منافسين`);

/** ArcGIS needs WebGL2. Some phones turn it off (e.g. iPhone Lockdown Mode, old iOS). */
const HAS_WEBGL2 = (() => {
  try { return !!document.createElement("canvas").getContext("webgl2"); } catch { return false; }
})();

const districtLabel = (d: DistrictFeature | null) => (d ? d.properties.nameAr ?? d.properties.nameEn ?? "" : "");

export default function MapPage() {
  const mapDiv = useRef<HTMLDivElement>(null);
  const viewRef = useRef<MapView | null>(null);
  const hexLayerRef = useRef<GraphicsLayer | null>(null);
  const districtLayerRef = useRef<GraphicsLayer | null>(null);
  const hexGraphicsRef = useRef<Map<string, Graphic>>(new Map());
  const detailsRef = useRef<HTMLDivElement>(null);

  const [category, setCategory] = useState<string>("");
  const [districtId, setDistrictId] = useState<number | null>(null);
  const [selectedH3, setSelectedH3] = useState<string | null>(null);
  const [snapshot, setSnapshot] = useState<string | null>(null);
  const [weights, setWeights] = useState<Weights>(DEFAULT_WEIGHTS);
  const [appliedWeights, setAppliedWeights] = useState<Weights>(DEFAULT_WEIGHTS);
  const selectedRef = useRef<string | null>(null);
  selectedRef.current = selectedH3;

  // Re-score 300 ms after the user stops moving a slider
  useEffect(() => {
    const t = setTimeout(() => setAppliedWeights(weights), 300);
    return () => clearTimeout(t);
  }, [weights]);

  const categories = useQuery({ queryKey: ["categories"], queryFn: getCategories });
  const districts = useQuery({ queryKey: ["districts"], queryFn: getDistricts });
  const score = useQuery({
    queryKey: ["score", districtId, category, appliedWeights],
    queryFn: () => getScore(districtId!, category, appliedWeights),
    // while re-scoring for new weights, keep showing the current map instead of blanking it
    placeholderData: (prev: ScoreResponse | undefined, prevQuery) =>
      prevQuery?.queryKey[1] === districtId && prevQuery?.queryKey[2] === category ? prev : undefined,
    enabled: districtId != null && !!category,
    // a 404 means "no populated hexagons here": show it at once instead of retrying
    retry: (count, err) => (err as { response?: { status?: number } })?.response?.status !== 404 && count < 1,
  });

  const districtList = useMemo(() => geoJsonFeatures(districts.data), [districts.data]);
  const selectedDistrict = districtList.find((d) => d.properties.id === districtId) ?? null;
  const selectedHex: HexProps | undefined = useMemo(
    () => score.data?.hexes.features.find((f) => f.properties.h3 === selectedH3)?.properties,
    [score.data, selectedH3],
  );
  const categoryLabel = categories.data?.find((c) => c.key === category);

  // ---- Create the map once ----
  useEffect(() => {
    if (!mapDiv.current || !HAS_WEBGL2) return;
    const districtLayer = new GraphicsLayer({ id: "districts", title: "الأحياء" });
    const hexLayer = createHexLayer();
    const map = new ArcMap({
      basemap: new Basemap({ style: new BasemapStyle({ id: "arcgis/streets", language: "ar" }) }),
      layers: [districtLayer, hexLayer],
    });
    const view = new MapView({ container: mapDiv.current, map, center: JEDDAH_CENTER, zoom: 11 });
    view.popupEnabled = false;
    viewRef.current = view;
    hexLayerRef.current = hexLayer;
    districtLayerRef.current = districtLayer;

    const click = view.on("click", async (event) => {
      const hit = await view.hitTest(event, { include: [hexLayer, districtLayer] });
      const graphics = hit.results.flatMap((r) => (r.type === "graphic" ? [r.graphic] : []));
      const hex = graphics.find((g) => g.layer === hexLayer);
      if (hex) { setSelectedH3(hex.attributes.h3); return; }
      const district = graphics.find((g) => g.layer === districtLayer);
      if (district) setDistrictId(district.attributes.id);
    });

    return () => { click.remove(); view.destroy(); viewRef.current = null; };
  }, []);

  // ---- District outlines ----
  useEffect(() => {
    const layer = districtLayerRef.current;
    if (!layer) return;
    layer.removeAll();
    for (const f of districtList) {
      const selected = f.properties.id === districtId;
      const g = graphicFromGeoJsonFeature(f, new SimpleFillSymbol({
        color: selected ? [11, 110, 79, 0.06] : [0, 0, 0, 0.01],
        outline: { color: selected ? [11, 110, 79, 1] : [40, 40, 40, 0.75], width: selected ? 2.5 : 1.2 },
      }));
      if (g) layer.add(g);
    }
  }, [districtList, districtId]);

  // ---- Zoom to the chosen district ----
  useEffect(() => {
    const view = viewRef.current;
    const g = districtLayerRef.current?.graphics.find((x) => x.attributes.id === districtId);
    if (view && g?.geometry) view.goTo(g.geometry, { duration: 600 }).catch(() => {});
    setSelectedH3(null);
  }, [districtId, category]);

  // ---- Scored hexes ----
  useEffect(() => {
    if (!hexLayerRef.current) return;
    hexGraphicsRef.current = renderHexes(hexLayerRef.current, score.data, selectedRef.current);
  }, [score.data]);

  // ---- Selected hex: highlight + zoom ----
  useEffect(() => {
    restyle(hexGraphicsRef.current, selectedH3);
    const g = selectedH3 ? hexGraphicsRef.current.get(selectedH3) : undefined;
    if (g?.geometry && viewRef.current) viewRef.current.goTo(g.geometry.extent!.clone().expand(4), { duration: 500 }).catch(() => {});
  }, [selectedH3]);

  // ---- Bring the "Why spot #n?" panel into view ----
  useEffect(() => {
    if (selectedH3) setTimeout(() => detailsRef.current?.scrollIntoView({ behavior: "smooth", block: "start" }), 50);
  }, [selectedH3]);

  // ---- Print: snapshot the map (WebGL canvas doesn't print), then open the print dialog ----
  async function handlePrint() {
    const view = viewRef.current;
    if (view) {
      try { setSnapshot((await view.takeScreenshot({ format: "png" })).dataUrl); } catch { setSnapshot(null); }
    }
    setTimeout(() => window.print(), 300);
  }

  return (
    <Box className="app-root" sx={{ display: "flex", flexDirection: { xs: "column", md: "row" }, height: "100dvh", width: "100vw" }}>
      <Paper className="side-panel" elevation={3} square
        sx={{ width: { xs: "100%", md: 400 }, height: { xs: "55%", md: "100%" }, order: { xs: 2, md: 1 },
              flexShrink: 0, display: "flex", flexDirection: "column", overflowY: "auto", zIndex: 1 }}>
        <Box sx={{ p: 2, pb: 1 }}>
          <Typography variant="h6" sx={{ fontWeight: 700 }}>أين أفتح محلي في جدة؟</Typography>
          <Typography variant="body2" color="text.secondary">
            كل خلية سداسية (حوالي 400 م) مقيّمة حسب الطلب والمنافسة وسهولة الوصول.
          </Typography>
        </Box>

        <Stack spacing={2} sx={{ px: 2, py: 1 }} className="no-print">
          <FormControl fullWidth size="small">
            <InputLabel id="cat-label">نوع النشاط</InputLabel>
            <Select labelId="cat-label" label="نوع النشاط" value={category}
              data-testid="category-select"
              onChange={(e) => setCategory(e.target.value)}>
              {categories.data?.map((c) => (
                <MenuItem key={c.key} value={c.key}>{c.labelAr}</MenuItem>
              ))}
            </Select>
          </FormControl>

          <Autocomplete
            size="small"
            options={districtList}
            loading={districts.isLoading}
            value={selectedDistrict}
            getOptionLabel={districtLabel}
            noOptionsText="لا يوجد حي بهذا الاسم"
            loadingText="جارٍ التحميل…"
            // match Arabic or English names
            filterOptions={(opts, { inputValue }) => {
              const q = inputValue.trim().toLowerCase();
              return q ? opts.filter((o) => `${o.properties.nameAr ?? ""} ${o.properties.nameEn ?? ""}`.toLowerCase().includes(q)) : opts;
            }}
            isOptionEqualToValue={(a, b) => a.properties.id === b.properties.id}
            onChange={(_, d) => setDistrictId(d?.properties.id ?? null)}
            renderInput={(params) => (
              <TextField {...params} label="الحي (أو اضغط عليه في الخريطة)" data-testid="district-select" />
            )}
          />

          <WeightsPanel weights={weights} onChange={setWeights} />
        </Stack>

        {(categories.isError || districts.isError) && (
          <Alert severity="error" sx={{ m: 2 }}>تعذّر الاتصال بالخادم. تأكد أن ShopFinder.Api يعمل على المنفذ 5080.</Alert>
        )}
        {score.isError && (
          (score.error as { response?: { status?: number } })?.response?.status === 404
            ? <Alert severity="info" sx={{ m: 2 }}>لا توجد بيانات سكانية في هذا الحي، فلا يوجد ما يُقيَّم. اختر حياً آخر.</Alert>
            : <Alert severity="error" sx={{ m: 2 }}>فشل التقييم: {errorText(score.error)}</Alert>
        )}
        {score.isFetching && <LinearProgress sx={{ mx: 2 }} />}

        {score.data && (
          <Box sx={{ px: 2, pt: 1 }}>
            <Typography variant="subtitle2" className="print-only">
              {categoryLabel?.labelAr} في حي {districtLabel(selectedDistrict)} · الأوزان: الطلب {pct(score.data.weights.demand)}،
              المنافسة {pct(score.data.weights.competition)}، الوصول للطريق {pct(score.data.weights.access)}
            </Typography>
            {snapshot && <img className="print-only map-snapshot" src={snapshot} alt="الخريطة" />}

            <Typography variant="subtitle1" sx={{ fontWeight: 700, mt: 1 }}>أفضل 5 مواقع</Typography>
            <List dense disablePadding>
              {score.data.top5.map((h) => (
                <ListItemButton key={h.h3} data-testid="top5-item" selected={h.h3 === selectedH3}
                  onClick={() => setSelectedH3(h.h3)} sx={{ borderRadius: 1 }}>
                  <Box sx={{ width: 28, height: 28, borderRadius: "50%", bgcolor: colorFor(h.scoreN), mr: 1.5,
                    display: "grid", placeItems: "center", fontWeight: 700, fontSize: 13, border: "1px solid #0003" }}>
                    {h.rank}
                  </Box>
                  <ListItemText
                    primary={`الدرجة ${Math.round(h.scoreAbs * 100)} من 100`}
                    secondary={`${num(h.population)} نسمة · ${competitorsText(h.competitors)} · ${
                      h.roadMeters != null ? `${num(h.roadMeters)} م عن طريق رئيسي` : "لا يوجد طريق رئيسي قريب"}`}
                  />
                </ListItemButton>
              ))}
            </List>
            <Legend />
          </Box>
        )}

        <div ref={detailsRef}>{selectedHex && score.data && <HexDetails hex={selectedHex} weights={score.data.weights} />}</div>

        <Box sx={{ flexGrow: 1 }} />
        <Box sx={{ p: 2 }} className="no-print">
          <Button fullWidth variant="outlined" startIcon={<PrintIcon />} disabled={!score.data} onClick={handlePrint}>
            طباعة التقرير
          </Button>
          <Typography variant="caption" color="text.secondary" sx={{ display: "block", mt: 1 }}>
            البيانات: © مساهمو OpenStreetMap ‏(ODbL)، و Kontur Population ‏(CC BY 4.0). تغطية المحلات في
            OpenStreetMap ناقصة، فاعتبر التقييم مؤشراً يساعدك وليس حكماً نهائياً.
          </Typography>
        </Box>
      </Paper>

      <Box className="map-container" sx={{ flexGrow: 1, position: "relative", order: { xs: 1, md: 2 }, minHeight: 0 }}>
        {!HAS_WEBGL2 && (
          <Alert severity="warning" sx={{ position: "absolute", inset: 8, zIndex: 2, alignItems: "center" }}>
            متصفحك لا يدعم عرض الخريطة (WebGL2). القائمة والتقييم يعملان، ويمكنك فتح أي موقع في خرائط Google
            من تفاصيله. على iPhone: حدّث iOS إلى 15 أو أحدث، وأوقف "وضع القفل" (Lockdown Mode) إن كان مفعّلاً،
            أو جرّب من الكمبيوتر.
          </Alert>
        )}
        {/* MapView owns this div's children, so React must not render anything inside it */}
        <div ref={mapDiv} style={{ position: "absolute", inset: 0 }} />
        {(districts.isLoading || categories.isLoading) && (
          <CircularProgress sx={{ position: "absolute", top: 16, right: 16, zIndex: 2 }} size={28} />
        )}
      </Box>
    </Box>
  );
}

function Legend() {
  return (
    <Stack direction="row" spacing={0.5} sx={{ my: 1.5, flexWrap: "wrap", alignItems: "center" }} useFlexGap>
      <Typography variant="caption" color="text.secondary" sx={{ width: "100%" }}>ألوان الخريطة مقارنةً بباقي الحي:</Typography>
      {SCORE_CLASSES.map((c) => (
        <Chip key={c.label} size="small" label={c.label}
          sx={{ bgcolor: c.color, color: "#222", border: "1px solid #0002" }} />
      ))}
    </Stack>
  );
}

function Factor({ label, value, invert }: { label: string; value: number; invert?: boolean }) {
  return (
    <Box>
      <Stack direction="row" sx={{ justifyContent: "space-between" }}>
        <Typography variant="caption">{label}</Typography>
        <Typography variant="caption">{(value * 100).toFixed(0)}</Typography>
      </Stack>
      <LinearProgress variant="determinate" value={value * 100} color={invert ? "error" : "primary"}
        sx={{ height: 6, borderRadius: 3 }} />
    </Box>
  );
}

const pct = (x: number) => `${Math.round(x * 100)}%`;

const WEIGHT_ROWS: { key: keyof Weights; label: string; short: string; hint: string }[] = [
  { key: "demand", label: "الطلب", short: "الطلب", hint: "عدد السكان والأماكن الجاذبة (مولات، مدارس، مساجد…)" },
  { key: "competition", label: "تجنّب المنافسين", short: "المنافسة", hint: "محلات من نفس النوع ضمن 500 م" },
  { key: "access", label: "الوصول للطريق", short: "الطريق", hint: "المسافة إلى أقرب طريق رئيسي" },
];

function WeightsPanel({ weights, onChange }: { weights: Weights; onChange: (w: Weights) => void }) {
  const total = weights.demand + weights.competition + weights.access || 1;
  const isDefault = WEIGHT_ROWS.every((r) => weights[r.key] === DEFAULT_WEIGHTS[r.key]);
  return (
    <Accordion disableGutters variant="outlined" data-testid="weights-panel">
      <AccordionSummary expandIcon={<ExpandMoreIcon />}>
        <Typography variant="body2" sx={{ fontWeight: 600 }}>
          ما الأهم لك؟{" "}
          <Typography component="span" variant="caption" color="text.secondary">
            {WEIGHT_ROWS.map((r) => `${r.short} ${Math.round((weights[r.key] / total) * 100)}%`).join(" · ")}
          </Typography>
        </Typography>
      </AccordionSummary>
      <AccordionDetails sx={{ pt: 0 }}>
        {WEIGHT_ROWS.map((r) => (
          <Box key={r.key} sx={{ mb: 1 }}>
            <Stack direction="row" sx={{ justifyContent: "space-between" }}>
              <Typography variant="body2">{r.label}</Typography>
              <Typography variant="body2" sx={{ fontWeight: 600 }}>{Math.round((weights[r.key] / total) * 100)}%</Typography>
            </Stack>
            <Slider size="small" min={0} max={100} step={5} value={weights[r.key]}
              aria-label={r.label} data-testid={`weight-${r.key}`}
              onChange={(_, v) => onChange({ ...weights, [r.key]: v as number })} />
            <Typography variant="caption" color="text.secondary" sx={{ display: "block", mt: -0.5 }}>{r.hint}</Typography>
          </Box>
        ))}
        <Button size="small" disabled={isDefault} onClick={() => onChange(DEFAULT_WEIGHTS)}>إرجاع الافتراضي</Button>
      </AccordionDetails>
    </Accordion>
  );
}

function HexDetails({ hex, weights }: { hex: HexProps; weights: ScoreResponse["weights"] }) {
  const anchors = Object.entries(hex.anchors).filter(([, n]) => n > 0);
  return (
    <Box sx={{ px: 2, py: 1.5 }}>
      <Divider sx={{ mb: 1.5 }} />
      <Typography variant="subtitle1" sx={{ fontWeight: 700 }}>لماذا الموقع رقم {hex.rank}؟</Typography>
      <Typography variant="caption" color="text.secondary">
        H3 {hex.h3} · {hex.lat.toFixed(5)}, {hex.lon.toFixed(5)}
      </Typography>
      <Stack spacing={1} sx={{ my: 1.5 }}>
        <Factor label={`الطلب (${pct(weights.demand)})`} value={hex.demandN} />
        <Factor label={`المنافسة (تُخصم ${pct(weights.competition)})`} value={hex.competitionN} invert />
        <Factor label={`الوصول للطريق (${pct(weights.access)})`} value={hex.accessN} />
      </Stack>
      <Typography variant="body2">👥 السكان في الخلية: <b>{num(hex.population)}</b></Typography>
      <Typography variant="body2">🏪 المنافسون ضمن 500 م: <b>{hex.competitors}</b></Typography>
      <Typography variant="body2">
        🛣️ أقرب طريق رئيسي: <b>{hex.roadMeters != null ? `${num(hex.roadMeters)} م` : "—"}</b>
        {hex.roadName ? ` (${hex.roadName})` : ""}
      </Typography>
      <Typography variant="body2" sx={{ mt: 1 }}>أماكن جاذبة ضمن 500 م:</Typography>
      {anchors.length === 0
        ? <Typography variant="body2" color="text.secondary">لا يوجد في البيانات</Typography>
        : (
          <Stack direction="row" spacing={0.5} sx={{ flexWrap: "wrap", mt: 0.5 }} useFlexGap>
            {anchors.map(([k, n]) => <Chip key={k} size="small" label={`${ANCHOR_LABELS[k] ?? k}: ${n}`} />)}
          </Stack>
        )}
      <Button size="small" sx={{ mt: 1 }} className="no-print"
        href={`https://www.google.com/maps?q=${hex.lat},${hex.lon}`} target="_blank" rel="noreferrer">
        افتح في خرائط Google
      </Button>
    </Box>
  );
}
