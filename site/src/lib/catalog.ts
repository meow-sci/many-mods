import data from '../generated/catalog.json';

export const catalog = data;
export const collections = catalog.collections;
export type Collection = (typeof collections)[number];
export type Part = Collection['parts'][number];
export type Blueprint = Collection['blueprints'][number];

export const partHref = (part: Part) => '/' + part.collection + '/' + part.slug + '/';
export const collectionHref = (collection: Collection) => '/' + collection.id + '/';
export const blueprintHref = (collection: Collection, sheet: Blueprint) => '/blueprints/#' + collection.id + '-' + sheet.id;
export const viewLabel: Record<string, string> = {
  'three-quarter': 'Three-quarter', front: 'Front', rear: 'Rear',
};
