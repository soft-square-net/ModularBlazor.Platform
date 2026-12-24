// The editor's toolbar icons (Lucide nodes), keyed by the name editor.js asks for. Whoever binds the editor registers
// them under its own prefix.

import {
  Bold, Italic, Link, Unlink, Heading2, Heading3, Heading4, List, ListOrdered, TextQuote, Undo2, Redo2, Check, X, Image, Tag,
} from 'lucide';

export const RICHTEXT_ICONS = {
  Bold, Italic, Link, Unlink, H2: Heading2, H3: Heading3, H4: Heading4, Bullets: List, Numbers: ListOrdered,
  Quote: TextQuote, Undo: Undo2, Redo: Redo2, Apply: Check, Cancel: X, Image, Keyword: Tag,
};
