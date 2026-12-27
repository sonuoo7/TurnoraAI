// Decorative stationery illustration. All bars and check marks are abstract paper details.
export function VisitPreview() {
  return (
    <div className="art" aria-hidden="true">
      <div className="art-grid" />
      <div className="orbit" />
      <div className="papers">
        <div className="paper base-paper" />
        <div className="paper middle-paper" />
        <div className="paper front-paper">
          <div className="paper-tab" />
          <div className="paper-symbol">
            <i />
            <i />
            <i />
          </div>
          <b />
          <b />
          {[0, 1, 2].map((i) => (
            <div className="paper-row" key={i}>
              <i />
              <span />
            </div>
          ))}
        </div>
      </div>
    </div>
  )
}
