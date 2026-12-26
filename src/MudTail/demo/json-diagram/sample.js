// The JSON Diagram demo's samples.

export const SAMPLES = {
  fruits: {
    label: 'Fruits',
    data: {
      direction: 'RIGHT',
      fruits: [
        { name: 'Apple', color: '#FF0000', details: { origin: 'Washington', season: 'Autumn' }, nutrients: { fiber: '2.4g', vitaminC: '4.6mg', sugar: '19g' } },
        { name: 'Banana', color: '#FFFF00', details: { origin: 'Costa Rica', season: 'Year-round' }, nutrients: { fiber: '2.6g', potassium: '358mg' } },
        { name: 'Orange', color: '#FFA500', details: { type: 'Citrus', season: 'Winter' }, nutrients: null },
      ],
      inStock: true,
      count: 3,
    },
  },
  arabic: {
    label: 'العربية',
    data: {
      العنوان: 'أخبار اليوم',
      الكاتب: { الاسم: 'أحمد جلال', البريد: 'ahmed@example.com' },
      الوسوم: ['سياسة', 'اقتصاد', 'رياضة'],
      'mixed key مفتاح': 'نص عربي with English words وأرقام ١٢٣ and 456',
      المنشور: true,
      التعليقات: null,
      عدد: 12345678901234567890,
      مسار: 'C:\\مجلد\\ملف.json',
    },
  },
  tricky: {
    label: 'Edge cases',
    text: '{"__proto__": {"polluted": true}, "constructor": 1, "big": 12345678901234567890123, "tiny": 1e-400, "esc": "line\\nbreak \\"quoted\\"", "html": "<img src=x onerror=alert(1)>", "empty": {}, "list": [], "nested": [[[[1]]]], "dup": 1, "dup": 2}',
  },
};

/** A large, generated document: about `count` records of 8 nodes each (default 50 000 nodes in all). */
export function bigSample(count = 6250) {
  const items = [];
  for (let i = 0; i < count; i += 1) {
    items.push({ id: i, title: `Item ${i} عنصر`, price: i * 1.5, tags: ['a', 'b'], ok: i % 2 === 0 });
  }
  return { generated: true, items };
}
