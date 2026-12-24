// Steam runs React's production build, whose elements can be changed: plugins count on it. The development build freezes them.
const { freeze } = Object;
Object.freeze = (o) => (o?.$$typeof ? o : freeze(o));
