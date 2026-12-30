import { useMemo, useState } from "react";

type Point = [number, number, number];
export type ChartData = {
  axis: "distance" | "elapsed_time" | "record";
  unit?: string;
  points: Point[];
  total_points: number;
  line_color: string;
  marker_color: string;
};

const left = 72, right = 682, top = 14, bottom = 199;
const color = (value: string, fallback: string) => /^#[0-9a-f]{6}$/i.test(value) ? value : fallback;

export function ResultChart({ chart, language }: { chart: ChartData; language: "zh" | "en" }) {
  const [selection, select] = useState(0);
  const en = language === "en";
  const number = useMemo(() => new Intl.NumberFormat(en ? "en-US" : "zh-CN", { maximumSignificantDigits: 7 }), [en]);
  const points = chart.points;
  const distance = chart.axis === "distance";
  const axis = distance ? (en ? "Distance (model coordinates)" : "距离（模型坐标单位）") :
    chart.axis === "elapsed_time" ? (en ? "Elapsed time" : "累计时间") + (chart.unit ? " (" + chart.unit + ")" : "") :
    en ? "Output record" : "输出记录";
  const title = distance ? (en ? "Water level profile" : "水位剖面图") : (en ? "Hydraulic head over time" : "水头时序图");
  const head = en ? "Hydraulic head" : "水头";
  if (!points.length) return null;
  const selected = points[Math.min(selection, points.length - 1)];
  const xs = points.map(([x]) => x), ys = points.map(([, y]) => y);
  const xmin = Math.min(...xs), xmax = Math.max(...xs);
  const ymin = Math.min(...ys), ymax = Math.max(...ys);
  const padding = ymax === ymin ? Math.max(Math.abs(ymin) * 0.01, 0.001) : (ymax - ymin) * 0.08;
  const x = (value: number) => xmax === xmin ? (left + right) / 2 : left + (value - xmin) / (xmax - xmin) * (right - left);
  const y = (value: number) => bottom - (value - ymin + padding) / (ymax - ymin + 2 * padding) * (bottom - top);
  const path = points.map(([px, py, segment], i) => (i > 0 && points[i - 1][2] === segment ? "L" : "M") + x(px) + "," + y(py)).join(" ");
  const rangeTitle = en ? "Inspect output points" : "查看各数据点";
  return <figure className="result-chart">
    <figcaption>{title}<span>{chart.total_points > points.length ? points.length + " / " + chart.total_points : points.length} {en ? "points" : "个数据点"}</span></figcaption>
    <svg viewBox="0 0 700 241" role="img" aria-label={title + " · " + axis + " · " + head}
      onPointerMove={(event) => {
        const rect = event.currentTarget.getBoundingClientRect();
        const mouse = (event.clientX - rect.left) / rect.width * 700;
        const index = points.reduce((nearest, point, j) => Math.abs(x(point[0]) - mouse) < Math.abs(x(points[nearest][0]) - mouse) ? j : nearest, 0);
        select(index);
      }}>
      {[0, 1, 2, 3, 4].map((tick) => {
        const value = ymin - padding + tick / 4 * (ymax - ymin + 2 * padding);
        return <g key={tick}><line className="chart-gridline" x1={left} x2={right} y1={y(value)} y2={y(value)} />
          <text x={left - 8} y={y(value) + 5} textAnchor="end">{number.format(value)}</text></g>;
      })}
      <line className="chart-crosshair" x1={x(selected[0])} x2={x(selected[0])} y1={top} y2={bottom} />
      <path className="chart-series" d={path} stroke={color(chart.line_color, "#075985")} />
      {points.length <= 70 && points.map(([px, py], index) =>
        <circle key={index} cx={x(px)} cy={y(py)} r={3} fill={color(chart.marker_color, "#075985")} />)}
      <circle className="chart-selected" cx={x(selected[0])} cy={y(selected[1])} r={6} />
      <text x={left} y={228}>{number.format(xmin)}</text>
      {xmax !== xmin && <text x={right} y={228} textAnchor="end">{number.format(xmax)}</text>}
    </svg>
    <label className="chart-point-picker">{rangeTitle}
      <input type="range" min={0} max={points.length - 1} value={selection}
        disabled={points.length === 1} onChange={(event) => select(Number(event.currentTarget.value))}
        aria-valuetext={axis + " " + number.format(selected[0]) + " · " + head + " " + number.format(selected[1])} />
    </label>
    <output className="chart-readout" data-chart-point={selection}>{axis} {number.format(selected[0])}<span>{head} {number.format(selected[1])}</span></output>
  </figure>;
}
