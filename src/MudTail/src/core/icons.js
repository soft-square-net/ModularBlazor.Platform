// SVG Icon Helper using Lucide icons in Vanilla JS
import {
  ImagePlus,
  Undo2,
  Redo2,
  RotateCcw,
  RotateCw,
  FlipHorizontal2,
  FlipVertical2,
  ZoomIn,
  ZoomOut,
  ScanEye,
  SquareSplitHorizontal,
  RefreshCw,
  Upload,
  Hand,
  Crop,
  Brush,
  Highlighter,
  Type,
  Square,
  Circle,
  ArrowUpRight,
  Pipette,
  Layers,
  Puzzle,
  Timer,
  Palette,
  LoaderCircle,
  GripVertical,
  ArrowUp,
  ArrowDown,
  Folder,
  FolderOpen,
  Newspaper,
  Trophy,
  Image,
  Globe,
  Tag,
  Pencil,
  Trash2,
  Plus,
  EllipsisVertical,
  Star,
  Archive,
  Send,
  Gauge,
  Search,
  LayoutDashboard,
  FileCode2,
  Columns,
  FolderTree,
  GitBranch,
  Database,
  Terminal,
  FileText,
  AlertCircle,
  FlaskConical,
  X,
  Pin,
  PinOff,
  Maximize2,
  ChevronDown,
  ChevronRight,
  Sun,
  Moon,
  Copy,
  Check,
  Menu,
  Download,
  Eye,
  EyeOff,
  Lock,
  Mail,
  User,
  ShieldCheck,
  Sliders,
  Sparkles,
  HelpCircle,
  Bell,
  Code,
  Scissors,
  ClipboardPaste,
  Share2,
  ArrowLeft,
  ArrowRight,
  ChevronLeft,
  House,
  Images,
  LayoutGrid,
  List,
  PanelRight,
  FolderPlus,
  FilePlus,
  ArrowUpDown,
  Info,
  TextCursorInput,
  Ellipsis,
  HardDrive,
  Clock,
  Users,
  SquareCheck,
  ExternalLink,
  LayoutList,
  FileImage,
  FileVideo,
  FileAudio,
  FileArchive,
  FileSpreadsheet,
  CircleCheck,
  CircleX,
  Minus,
  Minimize2,
  AppWindow,
  ChevronUp,
  Columns2,
  Rows2,
} from 'lucide';

const ICON_MAP = {
  palette: Palette,
  search: Search,
  dashboard: LayoutDashboard,
  docs: FileCode2,
  dock: Columns,
  folder: FolderTree,
  git: GitBranch,
  database: Database,
  terminal: Terminal,
  output: FileText,
  error: AlertCircle,
  test: FlaskConical,
  close: X,
  pin: Pin,
  pinOff: PinOff,
  maximize: Maximize2,
  chevronDown: ChevronDown,
  chevronRight: ChevronRight,
  sun: Sun,
  moon: Moon,
  copy: Copy,
  check: Check,
  menu: Menu,
  download: Download,
  eye: Eye,
  eyeOff: EyeOff,
  lock: Lock,
  mail: Mail,
  user: User,
  shield: ShieldCheck,
  sliders: Sliders,
  sparkles: Sparkles,
  help: HelpCircle,
  bell: Bell,
  code: Code,
  loader: LoaderCircle,
  gauge: Gauge,
  edit: Pencil,
  delete: Trash2,
  plus: Plus,
  more: EllipsisVertical,
  star: Star,
  archive: Archive,
  send: Send,
  grip: GripVertical,
  arrowUp: ArrowUp,
  arrowDown: ArrowDown,
  folderClosed: Folder,
  folderOpen: FolderOpen,
  file: FileText,
  news: Newspaper,
  trophy: Trophy,
  image: Image,
  globe: Globe,
  tag: Tag,
  imagePlus: ImagePlus,
  undo: Undo2,
  redo: Redo2,
  rotateLeft: RotateCcw,
  rotateRight: RotateCw,
  flipH: FlipHorizontal2,
  flipV: FlipVertical2,
  zoomIn: ZoomIn,
  zoomOut: ZoomOut,
  scanEye: ScanEye,
  split: SquareSplitHorizontal,
  refresh: RefreshCw,
  upload: Upload,
  hand: Hand,
  crop: Crop,
  brush: Brush,
  highlighter: Highlighter,
  type: Type,
  square: Square,
  circle: Circle,
  arrowUpRight: ArrowUpRight,
  pipette: Pipette,
  layers: Layers,
  plugin: Puzzle,
  timer: Timer,
  // Explorer
  cut: Scissors,
  paste: ClipboardPaste,
  share: Share2,
  back: ArrowLeft,
  forward: ArrowRight,
  chevronLeft: ChevronLeft,
  home: House,
  gallery: Images,
  viewTiles: LayoutGrid,
  viewList: List,
  viewDetails: LayoutList,
  detailsPane: PanelRight,
  folderPlus: FolderPlus,
  filePlus: FilePlus,
  sort: ArrowUpDown,
  info: Info,
  rename: TextCursorInput,
  ellipsis: Ellipsis,
  drive: HardDrive,
  clock: Clock,
  users: Users,
  selectAll: SquareCheck,
  openExternal: ExternalLink,
  fileImage: FileImage,
  fileVideo: FileVideo,
  fileAudio: FileAudio,
  fileArchive: FileArchive,
  fileSheet: FileSpreadsheet,
  success: CircleCheck,
  failed: CircleX,
  minus: Minus,
  restore: Minimize2,
  window: AppWindow,
  chevronUp: ChevronUp,
  sideBySide: Columns2,
  inline: Rows2,
};

/**
 * Adds icons (or replaces them): { name: lucideIconNode | '<path d="…"/>…' }. A string is the inner SVG markup of a
 * 24×24 stroke icon, like Lucide's. Returns the names that were added. Plugins use it through ctx.icons().
 */
export function registerIcons(icons) {
  const names = [];
  for (const [name, def] of Object.entries(icons ?? {})) {
    if (!Array.isArray(def) && typeof def !== 'string') throw new Error(`MudTail: icon "${name}" must be a Lucide icon node or SVG markup`);
    ICON_MAP[name] = def;
    names.push(name);
  }
  return names;
}

/** Removes icons added with registerIcons (or restores the given previous definitions). */
export function unregisterIcons(names, previous = {}) {
  for (const name of names) {
    if (previous[name]) ICON_MAP[name] = previous[name];
    else delete ICON_MAP[name];
  }
}

/** True when an icon with this name exists. */
export function hasIcon(name) {
  return Object.prototype.hasOwnProperty.call(ICON_MAP, name);
}

/**
 * Returns an SVG element for the requested icon name
 */
export function getIconSvg(name, size = 18, className = '') {
  const iconDef = ICON_MAP[name];
  if (typeof iconDef === 'string') {
    return `<svg xmlns="http://www.w3.org/2000/svg" width="${size}" height="${size}" viewBox="0 0 24 24" fill="none" stroke="currentColor" stroke-width="2" stroke-linecap="round" stroke-linejoin="round" class="lucide lucide-${name} ${className}">${iconDef}</svg>`;
  }
  if (!iconDef || !Array.isArray(iconDef)) {
    return `<span class="icon-fallback">${name}</span>`;
  }

  const childSvg = iconDef
    .map((item) => {
      if (!Array.isArray(item)) return '';
      const [childTag, childAttrs] = item;
      const attrsStr = Object.entries(childAttrs || {})
        .map(([k, v]) => `${k}="${v}"`)
        .join(' ');
      return `<${childTag} ${attrsStr}></${childTag}>`;
    })
    .join('');

  return `<svg xmlns="http://www.w3.org/2000/svg" width="${size}" height="${size}" viewBox="0 0 24 24" fill="none" stroke="currentColor" stroke-width="2" stroke-linecap="round" stroke-linejoin="round" class="lucide lucide-${name} ${className}">${childSvg}</svg>`;
}
