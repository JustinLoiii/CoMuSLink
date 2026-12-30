// Small ES2015-era polyfills required by assistant-ui when hosted by Chromium 75.
if (!(Array.prototype as any).at) {
  (Array.prototype as any).at = function (index: number) {
    const i = index < 0 ? this.length + index : index;
    return this[i];
  };
}
if (!(Object as any).hasOwn) (Object as any).hasOwn = (object: any, key: PropertyKey) => Object.prototype.hasOwnProperty.call(object, key);
if (!(window as any).queueMicrotask) (window as any).queueMicrotask = (callback: Function) => window.setTimeout(callback, 0);
import { createRoot } from "react-dom/client"; import Chat from "./main"; createRoot(document.getElementById("root")!).render(<Chat />);
