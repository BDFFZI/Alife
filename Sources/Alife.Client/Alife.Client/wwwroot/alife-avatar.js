export async function createAvatar(input) {
    const file = input.files[0];
    input.value = "";
    let image;
    try {
        image = await createImageBitmap(file);
    } catch (error) {
        if (error.name === "InvalidStateError") return null;
        throw error;
    }
    const side = Math.min(image.width, image.height);
    const size = Math.min(side, 192);
    const canvas = document.createElement("canvas");
    canvas.width = canvas.height = size;
    canvas.getContext("2d").drawImage(image,
        (image.width - side) / 2, (image.height - side) / 2, side, side,
        0, 0, size, size);
    image.close();
    const blob = await new Promise(resolve => canvas.toBlob(resolve));
    return new Uint8Array(await blob.arrayBuffer());
}
