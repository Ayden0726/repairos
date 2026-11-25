declare module "bwip-js" {
  const bwip: {
    toBuffer(options: { bcid: string; text: string; scale?: number; height?: number; includetext?: boolean }): Promise<Buffer>;
  };
  export default bwip;
}
